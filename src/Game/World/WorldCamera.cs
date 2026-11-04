using Core.DevConsole;
using Core.Geometry;
using Godot;

namespace Game.World;

/// <summary>
/// World camera (FR-UI-05): the arrows (and WASD where no hero takes them, <see cref="WasdPanEnabled"/>), the screen edge and
/// middle-drag pan; the wheel and +/- step through
/// <see cref="ZoomLevels"/> with smooth zoom towards the cursor; <c>F</c> returns to the follow target or the home
/// tile; the centre stays inside the map diamond. Keys are read as physical keys, so the Russian layout works the same.
/// Input is ignored while a text field has focus. The cinema tools (ADR 0019): <see cref="BeginShots"/>,
/// <see cref="PlayShot"/> and <see cref="EndShots"/> glide the camera through a scene with the player's input off and give
/// the view back as it was (or <see cref="CancelShots"/> at once); <see cref="AddTrauma"/> shakes it by whole pixels without
/// rotation; <see cref="SetLetterbox"/> slides the black bars in and out.
/// </summary>
public partial class WorldCamera : Camera2D
{
    /// <summary>Zoom steps, widest first (ADR 0010: integer ratios of 32×16 pixel art plus one overview step).</summary>
    public static readonly float[] ZoomLevels = [0.5f, 1f, 2f, 4f];

    private const int DefaultZoomIndex = 2;
    private const float KeyPanSpeed = 1100f;   // screen pixels per second
    private const float EdgePanSpeed = 900f;   // screen pixels per second
    private const float EdgeMargin = 10f;      // screen pixels
    private const float ZoomSharpness = 14f;   // 1/s, exponential approach
    private const float FollowSharpness = 14f; // 1/s

    private const int LetterboxLayer = 90; // over the HUD (Ui) and the letters, under the toasts' overlay (100)

    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Seed = 19 };
    private float _zoom = ZoomLevels[DefaultZoomIndex];
    private float _trauma;
    private float _shakeTime;
    private int _shakePixels = 6;
    private float _shakeDecay = 1.2f;
    private float _shakeFrequency = 18f;
    private CanvasLayer? _bars;
    private ColorRect? _barTop;
    private ColorRect? _barBottom;
    private float _barShown;
    private float _barTarget;
    private float _barFraction;
    private float _barSpeed = 1f;
    private Shot? _shot;
    private ShotState? _saved;
    private int _zoomIndex = DefaultZoomIndex;
    private Vector2? _zoomAnchorScreen;
    private Vector2 _zoomAnchorWorld;
    private bool _following;
    private int _mapSize;
    private Node2D? _followNode;
    private Func<Vector2>? _followProvider;

    /// <summary>When false the camera ignores the player (benchmarks, cut-scenes).</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>Shake trauma 0..1 (it decays; the offset grows with its square).</summary>
    public float Trauma => _trauma;

    /// <summary>True between <see cref="BeginShots"/> and the end of <see cref="EndShots"/> (or <see cref="CancelShots"/>).</summary>
    public bool InScene => _saved is not null;

    /// <summary>True while a glide of <see cref="PlayShot"/> or <see cref="EndShots"/> runs.</summary>
    public bool IsShotPlaying => _shot is not null;

    /// <summary>How far the black bars are in, 0 (gone) to 1 (fully shown).</summary>
    public float LetterboxShown => _barShown;

    /// <summary>When false the mouse at the window edge does not pan.</summary>
    public bool EdgePanEnabled { get; set; } = true;

    /// <summary>When false the arrow keys do not pan; the edge and middle-drag still pan.</summary>
    public bool KeyPanEnabled { get; set; } = true;

    /// <summary>
    /// When false W, A, S and D do not pan (wave 1a, CTRL-011: in a game with a hero they belong to the hero alone, the arrows,
    /// the edge, the middle button and the wheel move the camera); the menu backdrop and the benchmarks keep them.
    /// </summary>
    public bool WasdPanEnabled { get; set; } = true;

    /// <summary>Tile <c>F</c> returns to when there is no follow target (the start tile).</summary>
    public Vector2I HomeTile { get; set; }

    /// <summary>Node the camera follows after <c>F</c> or <see cref="FollowTarget"/> is set; null for none.</summary>
    public Node2D? FollowTarget
    {
        get => _followNode;
        set
        {
            _followNode = value;
            _following = value is not null || FollowProvider is not null;
        }
    }

    /// <summary>Alternative to <see cref="FollowTarget"/>: a function returning the world point to follow.</summary>
    public Func<Vector2>? FollowProvider
    {
        get => _followProvider;
        set
        {
            _followProvider = value;
            _following = value is not null || _followNode is not null;
        }
    }

    /// <summary>True while the camera tracks the follow target (manual panning stops it, <c>F</c> resumes).</summary>
    public bool IsFollowing => _following && (FollowTarget is not null || FollowProvider is not null);

    /// <summary>Index into <see cref="ZoomLevels"/> the camera is heading to.</summary>
    public int ZoomIndex => _zoomIndex;

    /// <summary>Side of the bound map in tiles (0 while unbound: no clamping).</summary>
    public int MapSize => _mapSize;

    /// <summary>World rectangle visible on screen.</summary>
    public Rect2 VisibleWorldRect
    {
        get
        {
            Vector2 size = GetViewportRect().Size / _zoom;
            return new Rect2(Position - (size / 2), size);
        }
    }

    /// <summary>Bounding rectangle, in tiles, of the ground tiles under the screen, clipped to the map (empty when unbound).</summary>
    public Rect2I VisibleTileRect
    {
        get
        {
            if (_mapSize <= 0)
            {
                return default;
            }

            Rect2 view = VisibleWorldRect;
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;
            foreach (Vector2 c in new[] { view.Position, new Vector2(view.End.X, view.Position.Y), view.End, new Vector2(view.Position.X, view.End.Y) })
            {
                (int x, int y) = IsoProjection.TileAtPixel((int)Math.Floor(c.X), (int)Math.Floor(c.Y));
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }

            minX = Math.Clamp(minX, 0, _mapSize - 1);
            minY = Math.Clamp(minY, 0, _mapSize - 1);
            maxX = Math.Clamp(maxX, 0, _mapSize - 1);
            maxY = Math.Clamp(maxY, 0, _mapSize - 1);
            return new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }
    }

    /// <summary>Sets the map the camera is clamped to and its home tile.</summary>
    public void SetMap(int mapSize, Vector2I homeTile)
    {
        _mapSize = mapSize;
        HomeTile = homeTile;
        Position = ClampToMap(Position);
    }

    /// <summary>Centres the camera on tile (<paramref name="x"/>, <paramref name="y"/>) immediately and stops following.</summary>
    public void CenterOnTile(int x, int y)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        CenterOnWorld(new Vector2(px, py));
    }

    /// <summary>Carries out a console camera request (<c>goto x y</c>); does nothing for null.</summary>
    /// <returns>True when the camera moved.</returns>
    public bool Apply(CameraRequest? request)
    {
        if (request is null)
        {
            return false;
        }

        CenterOnTile(request.TileX, request.TileY);
        return true;
    }

    /// <summary>Centres the camera on a world point immediately and stops following.</summary>
    public void CenterOnWorld(Vector2 world)
    {
        _following = false;
        _zoomAnchorScreen = null;
        Position = ClampToMap(world);
        ResetSmoothing();
    }

    /// <summary>Jumps to a zoom step (index into <see cref="ZoomLevels"/>) without smoothing.</summary>
    public void SetZoomIndex(int index, bool smooth = false)
    {
        _zoomIndex = Math.Clamp(index, 0, ZoomLevels.Length - 1);
        _zoomAnchorScreen = null;
        if (!smooth)
        {
            _zoom = ZoomLevels[_zoomIndex];
            Zoom = new Vector2(_zoom, _zoom);
        }
    }

    /// <summary>Steps the zoom in (+1) or out (−1), keeping the world point under <paramref name="screenAnchor"/> in place.</summary>
    public void StepZoom(int direction, Vector2? screenAnchor = null)
    {
        int next = Math.Clamp(_zoomIndex + direction, 0, ZoomLevels.Length - 1);
        if (next == _zoomIndex)
        {
            return;
        }

        _zoomIndex = next;
        Vector2 anchor = screenAnchor ?? (GetViewportRect().Size / 2);
        _zoomAnchorScreen = anchor;
        _zoomAnchorWorld = ScreenToWorld(anchor);
    }

    /// <summary>Returns to the follow target if there is one, otherwise centres on <see cref="HomeTile"/>.</summary>
    public void Recenter()
    {
        if (FollowTarget is not null || FollowProvider is not null)
        {
            _following = true;
            Position = ClampToMap(FollowPoint());
            return;
        }

        CenterOnTile(HomeTile.X, HomeTile.Y);
    }

    /// <summary>
    /// Follows the target again, gliding back to it (wave 1a: the hero is steered while the camera looks elsewhere, so the hero
    /// never walks off the screen). Does nothing without a follow target or while following already.
    /// </summary>
    public void ResumeFollow()
    {
        if (!IsFollowing && (FollowTarget is not null || FollowProvider is not null) && _shot is null && _saved is null)
        {
            _following = true;
            _zoomAnchorScreen = null;
        }
    }

    /// <summary>
    /// Stops following without moving (command mode, FR-UI-11): the camera stays where it is and pans freely; <c>F</c> or
    /// <see cref="Recenter"/> goes back to the follow target.
    /// </summary>
    public void Release()
    {
        _following = false;
        _zoomAnchorScreen = null;
    }

    /// <summary>Sets the shake: the largest offset in screen pixels, the trauma lost per second and the noise speed.</summary>
    public void ConfigureShake(int maxPixels, float decayPerSecond, float frequency)
    {
        _shakePixels = Math.Max(0, maxPixels);
        _shakeDecay = Math.Max(0.01f, decayPerSecond);
        _shakeFrequency = Math.Max(0.1f, frequency);
    }

    /// <summary>Adds shake trauma (clamped to 1): a broken gate 0.6, a fallen hero 0.8.</summary>
    public void AddTrauma(float amount) => _trauma = Math.Clamp(_trauma + Math.Max(0f, amount), 0f, 1f);

    /// <summary>
    /// Slides the black bars in (<paramref name="on"/>) or out over <paramref name="seconds"/>; each bar is
    /// <paramref name="fraction"/> of the screen height. 0 seconds jumps.
    /// </summary>
    public void SetLetterbox(bool on, float fraction, float seconds)
    {
        EnsureBars();
        _barFraction = Math.Clamp(fraction, 0f, 0.5f);
        _barTarget = on ? 1f : 0f;
        _barSpeed = seconds <= 0f ? float.PositiveInfinity : 1f / seconds;
        if (seconds <= 0f)
        {
            _barShown = _barTarget;
        }

        PlaceBars();
    }

    /// <summary>
    /// Starts a scene: remembers where the camera is (position, zoom step, following, input) and takes the input away. Calling it
    /// again inside a scene keeps the first state.
    /// </summary>
    public void BeginShots()
    {
        _saved ??= new ShotState(Position, _zoomIndex, _following, InputEnabled);
        InputEnabled = false;
        _following = false;
        _zoomAnchorScreen = null;
    }

    /// <summary>
    /// Glides to <paramref name="world"/> and zoom step <paramref name="zoomIndex"/> in <paramref name="seconds"/> (sine
    /// ease in and out); <paramref name="done"/> runs on arrival. The zoom is fractional only while moving and lands on its
    /// step (pixel art must not swim at rest, ADR 0010). Starts a scene if none runs.
    /// </summary>
    public void PlayShot(Vector2 world, int zoomIndex, float seconds, Action? done = null)
    {
        BeginShots();
        int index = Math.Clamp(zoomIndex, 0, ZoomLevels.Length - 1);
        _shot = new Shot(Position, ClampToMap(world), _zoom, index, Math.Max(0.01f, seconds), done);
    }

    /// <summary>Glides back to where the scene began in <paramref name="seconds"/>, then gives the camera back (following, input).</summary>
    public void EndShots(float seconds, Action? done = null)
    {
        if (_saved is not ShotState saved)
        {
            done?.Invoke();
            return;
        }

        Vector2 back = saved.Following ? ClampToMap(FollowPoint()) : saved.Position;
        _shot = new Shot(Position, back, _zoom, saved.ZoomIndex, Math.Max(0.01f, seconds), () =>
        {
            Restore();
            done?.Invoke();
        });
    }

    /// <summary>Ends a scene at once (a click or Esc skipped it): the camera is back where it was, the bars are gone.</summary>
    public void CancelShots()
    {
        _shot = null;
        if (_saved is not null)
        {
            Position = _saved.Value.Following ? ClampToMap(FollowPoint()) : _saved.Value.Position;
            Restore();
        }

        SetLetterbox(false, _barFraction, 0f);
    }

    /// <summary>Viewport (screen) position of a world point; the inverse of <see cref="ScreenToWorld"/>.</summary>
    public Vector2 WorldToScreen(Vector2 world) => ((world - Position) * _zoom) + (GetViewportRect().Size / 2);

    /// <summary>World point under a viewport (screen) position.</summary>
    public Vector2 ScreenToWorld(Vector2 screen) => Position + ((screen - (GetViewportRect().Size / 2)) / _zoom);

    public override void _Ready()
    {
        Zoom = new Vector2(_zoom, _zoom);
        PositionSmoothingEnabled = false;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StepCinema(dt);
        if (_shot is not null)
        {
            StepShot(dt);
            return;
        }

        Vector2 pan = InputEnabled ? ReadPan() : Vector2.Zero;
        if (pan != Vector2.Zero)
        {
            _following = false;
            Position += pan * dt / _zoom;
        }
        else if (IsFollowing)
        {
            Vector2 target = FollowPoint();
            Position = Position.Lerp(target, 1f - MathF.Exp(-FollowSharpness * dt));
        }

        float targetZoom = ZoomLevels[_zoomIndex];
        if (!Mathf.IsEqualApprox(_zoom, targetZoom))
        {
            _zoom = Mathf.Lerp(_zoom, targetZoom, 1f - MathF.Exp(-ZoomSharpness * dt));
            if (Mathf.Abs(_zoom - targetZoom) < 0.001f)
            {
                _zoom = targetZoom;
            }

            Zoom = new Vector2(_zoom, _zoom);
            if (_zoomAnchorScreen is Vector2 anchor && !IsFollowing)
            {
                // Keep the anchored world point under the same screen point while the zoom moves.
                Position = _zoomAnchorWorld - ((anchor - (GetViewportRect().Size / 2)) / _zoom);
            }
        }
        else
        {
            _zoomAnchorScreen = null;
        }

        Position = ClampToMap(Position);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheelUp:
                StepZoom(+1, wheelUp.Position);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheelDown:
                StepZoom(-1, wheelDown.Position);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Middle) != 0:
                _following = false;
                _zoomAnchorScreen = null;
                Position = ClampToMap(Position - (motion.Relative / _zoom));
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                HandleKey(key);
                break;
        }
    }

    private void HandleKey(InputEventKey key)
    {
        switch (key.PhysicalKeycode)
        {
            case Key.F:
                Recenter();
                break;
            case Key.Equal or Key.KpAdd:
                StepZoom(+1);
                break;
            case Key.Minus or Key.KpSubtract:
                StepZoom(-1);
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    // Screen-space pan velocity from keys and the window edge.
    private Vector2 ReadPan()
    {
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            return Vector2.Zero;
        }

        Vector2 dir = Vector2.Zero;
        bool wasd = WasdPanEnabled;
        if (KeyPanEnabled)
        {
            if ((wasd && Input.IsPhysicalKeyPressed(Key.A)) || Input.IsPhysicalKeyPressed(Key.Left))
            {
                dir.X -= 1;
            }

            if ((wasd && Input.IsPhysicalKeyPressed(Key.D)) || Input.IsPhysicalKeyPressed(Key.Right))
            {
                dir.X += 1;
            }

            if ((wasd && Input.IsPhysicalKeyPressed(Key.W)) || Input.IsPhysicalKeyPressed(Key.Up))
            {
                dir.Y -= 1;
            }

            if ((wasd && Input.IsPhysicalKeyPressed(Key.S)) || Input.IsPhysicalKeyPressed(Key.Down))
            {
                dir.Y += 1;
            }
        }

        if (dir != Vector2.Zero)
        {
            return dir.Normalized() * KeyPanSpeed;
        }

        if (!EdgePanEnabled || !DisplayServer.WindowIsFocused())
        {
            return Vector2.Zero;
        }

        Vector2 size = GetViewportRect().Size;
        Vector2 mouse = GetViewport().GetMousePosition();
        if (mouse.X < 0 || mouse.Y < 0 || mouse.X > size.X || mouse.Y > size.Y)
        {
            return Vector2.Zero;
        }

        Vector2 edge = Vector2.Zero;
        edge.X = mouse.X <= EdgeMargin ? -1 : mouse.X >= size.X - EdgeMargin ? 1 : 0;
        edge.Y = mouse.Y <= EdgeMargin ? -1 : mouse.Y >= size.Y - EdgeMargin ? 1 : 0;
        return edge == Vector2.Zero ? Vector2.Zero : edge.Normalized() * EdgePanSpeed;
    }

    private Vector2 FollowPoint() => FollowProvider?.Invoke() ?? FollowTarget?.GlobalPosition ?? Position;

    // The shake and the bars move every frame, in or out of a scene.
    private void StepCinema(float dt)
    {
        _trauma = Math.Max(0f, _trauma - (_shakeDecay * dt));
        if (_trauma > 0f)
        {
            _shakeTime += dt * _shakeFrequency;
            float amount = _trauma * _trauma * _shakePixels;
            // Whole screen pixels: a fractional offset would blur the pixel art; no rotation for the same reason.
            Offset = new Vector2(MathF.Round(_noise.GetNoise2D(_shakeTime, 0f) * amount), MathF.Round(_noise.GetNoise2D(0f, _shakeTime) * amount)) / _zoom;
        }
        else if (Offset != Vector2.Zero)
        {
            Offset = Vector2.Zero;
        }

        if (!Mathf.IsEqualApprox(_barShown, _barTarget))
        {
            _barShown = float.IsPositiveInfinity(_barSpeed) ? _barTarget : Mathf.MoveToward(_barShown, _barTarget, _barSpeed * dt);
            PlaceBars();
        }
    }

    // One frame of a glide: sine ease in and out of the position and the zoom; on arrival the zoom lands on its step.
    private void StepShot(float dt)
    {
        Shot shot = _shot!;
        shot.Elapsed += dt;
        float t = Math.Clamp(shot.Elapsed / shot.Seconds, 0f, 1f);
        float eased = -(MathF.Cos(MathF.PI * t) - 1f) / 2f;
        float target = ZoomLevels[shot.ZoomIndex];
        _zoom = Mathf.Lerp(shot.FromZoom, target, eased);
        Position = ClampToMap(shot.From.Lerp(shot.To, eased));
        if (t >= 1f)
        {
            _zoom = target;
            _zoomIndex = shot.ZoomIndex;
            _shot = null;
        }

        Zoom = new Vector2(_zoom, _zoom);
        if (t >= 1f)
        {
            shot.Done?.Invoke();
        }
    }

    // Gives the camera back after a scene: the zoom step, following and input as they were.
    private void Restore()
    {
        if (_saved is not ShotState saved)
        {
            return;
        }

        _saved = null;
        _zoomIndex = saved.ZoomIndex;
        _zoom = ZoomLevels[_zoomIndex];
        Zoom = new Vector2(_zoom, _zoom);
        _following = saved.Following;
        InputEnabled = saved.InputEnabled;
        _zoomAnchorScreen = null;
    }

    // The two black bars on their own canvas layer (camera transforms do not reach a canvas layer).
    private void EnsureBars()
    {
        if (_bars is not null)
        {
            return;
        }

        _bars = new CanvasLayer { Name = "Letterbox", Layer = LetterboxLayer };
        _barTop = new ColorRect { Name = "Top", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        _barBottom = new ColorRect { Name = "Bottom", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bars.AddChild(_barTop);
        _bars.AddChild(_barBottom);
        AddChild(_bars);
    }

    private void PlaceBars()
    {
        if (_barTop is null || _barBottom is null || !IsInsideTree())
        {
            return;
        }

        Vector2 size = GetViewportRect().Size;
        float height = MathF.Round(size.Y * _barFraction * _barShown);
        _barTop.Visible = height > 0;
        _barBottom.Visible = height > 0;
        _barTop.Position = Vector2.Zero;
        _barTop.Size = new Vector2(size.X, height);
        _barBottom.Position = new Vector2(0, size.Y - height);
        _barBottom.Size = new Vector2(size.X, height);
    }

    // Where the camera was when a scene began.
    private readonly record struct ShotState(Vector2 Position, int ZoomIndex, bool Following, bool InputEnabled);

    // A glide from one point and zoom to another.
    private sealed class Shot(Vector2 from, Vector2 to, float fromZoom, int zoomIndex, float seconds, Action? done)
    {
        public Vector2 From { get; } = from;

        public Vector2 To { get; } = to;

        public float FromZoom { get; } = fromZoom;

        public int ZoomIndex { get; } = zoomIndex;

        public float Seconds { get; } = seconds;

        public Action? Done { get; } = done;

        public float Elapsed { get; set; }
    }

    // Keeps the centre inside the map diamond: convert to continuous tile coordinates, clamp to [0, size], convert back.
    private Vector2 ClampToMap(Vector2 world)
    {
        if (_mapSize <= 0)
        {
            return world;
        }

        float a = (world.X - IsoProjection.HalfWidth) / IsoProjection.TileWidth;
        float b = world.Y / IsoProjection.TileHeight;
        float tx = Math.Clamp(b + a, 0, _mapSize);
        float ty = Math.Clamp(b - a, 0, _mapSize);
        return new Vector2((IsoProjection.HalfWidth * (tx - ty)) + IsoProjection.HalfWidth, IsoProjection.HalfHeight * (tx + ty));
    }
}
