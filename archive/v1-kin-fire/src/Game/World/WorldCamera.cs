using Core.DevConsole;
using Core.Geometry;
using Game.Battle;
using Game.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// World camera (FR-UI-05, ADR 0031): the arrows (and W, A, S, D where the chief does not take them, <see cref="WasdPanEnabled"/>), the screen edge, middle-drag and a
/// two-finger trackpad scroll pan; the wheel, a pinch and +/- zoom through the steps of <c>data/ui/camera.json</c> towards the point
/// under the cursor (also while following: the zoom then lets the target go, <c>F</c> follows it again). A change of step glides in the logarithm of the zoom; at rest the zoom is exactly a step
/// and the centre lies on the grid of <c>1/zoom</c> world pixels, so the pixel art stays sharp. Wheel and gesture events over a
/// control that takes the mouse never reach the map. <c>F</c> returns to the follow target or the home tile; the centre stays
/// inside the map diamond, below zoom 1 so far inside that the void beyond the edge stays small. Keys are read as physical keys,
/// so the Russian layout works the same. Input is ignored while a text field has focus. The cinema tools (ADR 0019):
/// <see cref="BeginShots"/>, <see cref="PlayShot"/> and <see cref="EndShots"/> glide the camera through a scene with the player's
/// input off and give the view back as it was (or <see cref="CancelShots"/> at once); <see cref="AddTrauma"/> shakes it by whole
/// pixels without rotation; <see cref="SetLetterbox"/> slides the black bars in and out.
/// </summary>
public partial class WorldCamera : Camera2D
{
    /// <summary>Screen pixels per second the arrows pan.</summary>
    public const float KeyPanSpeed = 1100f;

    private const float EdgePanSpeed = 900f;   // screen pixels per second
    private const float EdgeMargin = 10f;      // screen pixels
    private const float FollowSharpness = 14f; // 1/s

    private const int LetterboxLayer = 90; // over the HUD (Ui) and the letters, under the toasts' overlay (100)

    private static CameraFile? _settings;

    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Seed = 19 };
    private readonly ZoomMotion _motion = new(Settings.Steps, Settings.DefaultIndex, Settings.EaseSeconds);
    private readonly WheelAccumulator _wheel = new(Settings.WheelResetSeconds);
    private float _zoom = Settings.DefaultStep;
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
    private Vector2? _zoomAnchorScreen;
    private Vector2 _zoomAnchorWorld;
    private float _sinceGesture;
    private Vector2 _shakeOffset;
    private Vector2 _snapOffset;
    private bool _following;
    private int _mapSize;
    private Node2D? _followNode;
    private Func<Vector2>? _followProvider;
    private Shot? _glide;
    private (Vector2 Position, bool Following)? _cityView;
    private int _zoomBeforeField = -1;

    /// <summary>
    /// The bounds of the battle theatre the camera is held in (iteration 2, Б22, 03_combat_design §17.5: the theatre plus
    /// <c>data/ui/battle.json marginTiles</c>, at least <c>minBoundsTiles</c> a side), or null in the city.
    /// </summary>
    public TileBounds? TheatreBounds { get; private set; }

    /// <summary>True while the battle's field view is on (Tab: the widest zoom step; 03 §17.5 «Обзор поля»).</summary>
    public bool FieldView => _zoomBeforeField >= 0;

    /// <summary>True while the camera glides into or out of a battle theatre.</summary>
    public bool IsGliding => _glide is not null;

    /// <summary>
    /// The zoom data (<c>data/ui/camera.json</c>), read once. A missing or invalid file is an error in the log, and the camera
    /// then rests on zoom 1 alone.
    /// </summary>
    public static CameraFile Settings => _settings ??= LoadSettings();

    /// <summary>The zoom steps, widest first (ADR 0031).</summary>
    public static IReadOnlyList<float> Steps => Settings.Steps;

    /// <summary>At this zoom and wider the world drops its small details (decor, life, shadows of creatures; ADR 0031).</summary>
    public static float LodBelow => Settings.LodBelow;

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
    /// When false W, A, S and D do not pan. The owner's rule of 12.12.2026 (P-348, ADR 0041): in a game outside the battle mode they walk
    /// the chief while he is in the player's hands (<c>Game.Gameplay.PlayerInput</c> switches this off then); in the battle mode, while the
    /// chief is out of the player's hands and on the menu backdrop they pan.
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

    /// <summary>True while the camera tracks the follow target (manual panning and zooming stop it, <c>F</c> resumes).</summary>
    public bool IsFollowing => _following && (FollowTarget is not null || FollowProvider is not null);

    /// <summary>Index into <see cref="Steps"/> of the step the camera rests on or heads to.</summary>
    public int ZoomIndex => _motion.Target;

    /// <summary>The step the camera rests on or heads to.</summary>
    public float TargetZoom => Steps[_motion.Target];

    /// <summary>The zoom now (between two steps only while gliding or pinching).</summary>
    public float CurrentZoom => _zoom;

    /// <summary>True while the zoom glides between steps or a pinch holds it.</summary>
    public bool IsZooming => _motion.IsMoving;

    /// <summary>True at the zoom of <see cref="LodBelow"/> and wider: the small details of the world are off.</summary>
    public bool IsLodZoom => _zoom <= LodBelow + 1e-4f;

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

    /// <summary>The index of the step nearest to <paramref name="zoom"/> (in the logarithm).</summary>
    public static int StepIndexOf(float zoom) => CameraZoomMath.NearestStep(Steps, zoom);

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
        _glide = null; // a jump wins over the battle mode's glide
        _following = false;
        _zoomAnchorScreen = null;
        Position = ClampToMap(world);
        ResetSmoothing();
        PlaceOnPixelGrid();
    }

    /// <summary>Jumps (or with <paramref name="smooth"/> glides) to the step nearest to <paramref name="zoom"/>, around the screen centre.</summary>
    public void SetZoom(float zoom, bool smooth = false)
    {
        int index = StepIndexOf(zoom);
        _zoomAnchorScreen = null;
        if (smooth)
        {
            _motion.GoTo(index);
            return;
        }

        _motion.Jump(index);
        ApplyZoom(_motion.Current);
        Position = ClampToMap(Position);
        PlaceOnPixelGrid();
    }

    /// <summary>
    /// Steps the zoom in (+1) or out (−1), gliding there and keeping the world point under <paramref name="screenAnchor"/> in
    /// place (the screen centre without one: then following goes on, otherwise it stops).
    /// </summary>
    public void StepZoom(int direction, Vector2? screenAnchor = null)
    {
        if (direction == 0)
        {
            return;
        }

        if (!_motion.Step(direction))
        {
            AskForMap(direction);
            return;
        }

        AnchorAt(screenAnchor);
    }

    /// <summary>
    /// Step 4, wave 4.9 (UX-28, P-337): raised when the player zooms out past the widest step (<see cref="MapZoomRules.OnCameraStep"/>); the
    /// game root opens the window «Мир» then, as the camera's farthest step. Never raised while a battle theatre holds the camera.
    /// </summary>
    public event Action? MapRequested;

    // A step out of the widest zoom is the map's: the owner of the camera decides whether it is open already.
    private void AskForMap(int direction)
    {
        if (TheatreBounds is null && !InScene && MapZoomRules.OnCameraStep(_motion.Target, direction, mapOpen: false) == MapZoomAction.OpenMap)
        {
            MapRequested?.Invoke();
        }
    }

    /// <summary>Returns to the follow target if there is one, otherwise centres on <see cref="HomeTile"/>.</summary>
    public void Recenter()
    {
        if (FollowTarget is not null || FollowProvider is not null)
        {
            _glide = null;
            _following = true;
            _zoomAnchorScreen = null;
            Position = ClampToMap(FollowPoint());
            return;
        }

        CenterOnTile(HomeTile.X, HomeTile.Y);
    }

    /// <summary>
    /// Follows the target again, gliding back to it (the photo mode gives the camera back so). Does nothing without a follow target or
    /// while following already.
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

    /// <summary>
    /// Enters the battle mode's camera (iteration 2, Б22, 03_combat_design §17.5): remembers where the camera is in the city, holds it
    /// in <paramref name="bounds"/> from now on and glides to their centre in <paramref name="seconds"/>; the zoom stays.
    /// </summary>
    public void EnterTheatre(TileBounds bounds, float seconds)
    {
        _cityView ??= (Position, _following);
        TheatreBounds = bounds;
        _following = false;
        _zoomAnchorScreen = null;
        (int px, int py) = IsoProjection.TileCenter(bounds.Center.X, bounds.Center.Y);
        GlideTo(new Vector2(px, py), seconds, null);
    }

    /// <summary>
    /// Leaves the battle mode's camera: the field view ends, the bounds go, and the camera glides back in <paramref name="seconds"/> to
    /// where it was in the city (to the hero when it followed it, and follows again); the zoom stays.
    /// </summary>
    public void LeaveTheatre(float seconds)
    {
        if (FieldView)
        {
            ToggleFieldView();
        }

        TheatreBounds = null;
        if (_cityView is not { } city)
        {
            return;
        }

        _cityView = null;
        GlideTo(city.Following ? FollowPoint() : city.Position, seconds, () => _following = city.Following && (FollowTarget is not null || FollowProvider is not null));
    }

    /// <summary>
    /// The battle's field view (Tab, 03_combat_design §17.5 «Обзор поля»): the camera goes to the widest zoom step and back to the step
    /// it had. Does nothing outside a theatre.
    /// </summary>
    public void ToggleFieldView()
    {
        if (_zoomBeforeField >= 0)
        {
            int back = _zoomBeforeField;
            _zoomBeforeField = -1;
            _motion.GoTo(back);
            AnchorAt(null);
            return;
        }

        if (TheatreBounds is null)
        {
            return;
        }

        _zoomBeforeField = _motion.Target;
        _motion.GoTo(0);
        AnchorAt(null);
    }

    // A glide of the battle mode (not a scene: the input stays, the zoom stays). Inside a scene the scene keeps the camera.
    private void GlideTo(Vector2 world, float seconds, Action? done)
    {
        if (_saved is not null)
        {
            done?.Invoke();
            return;
        }

        _glide = new Shot(Position, ClampToMap(world), _zoom, _motion.Target, Math.Max(0.01f, seconds), done);
    }

    // One frame of a battle glide: sine ease in and out of the position.
    private void StepGlide(float dt)
    {
        Shot glide = _glide!;
        glide.Elapsed += dt;
        float t = Math.Clamp(glide.Elapsed / glide.Seconds, 0f, 1f);
        float eased = -(MathF.Cos(MathF.PI * t) - 1f) / 2f;
        Position = ClampToMap(glide.From.Lerp(glide.To, eased));
        if (t >= 1f)
        {
            _glide = null;
            glide.Done?.Invoke();
        }
    }

    /// <summary>Sets the shake: the largest offset in screen pixels, the trauma lost per second and the noise speed.</summary>
    public void ConfigureShake(int maxPixels, float decayPerSecond, float frequency)
    {
        _shakePixels = Math.Max(0, maxPixels);
        _shakeDecay = Math.Max(0.01f, decayPerSecond);
        _shakeFrequency = Math.Max(0.1f, frequency);
    }

    /// <summary>Adds shake trauma (clamped to 1): a broken gate 0.6, a fallen hero 0.8.</summary>
    public void AddTrauma(float amount) =>
        _trauma = Math.Clamp(_trauma + (Math.Max(0f, amount) * ShakeRules.Trauma(Sim.UserSettings.Shake)), 0f, 1f); // Q25: «Тряска и вспышки».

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
        _saved ??= new ShotState(Position, _motion.Target, _following, InputEnabled);
        InputEnabled = false;
        _following = false;
        _zoomAnchorScreen = null;
        if (_motion.IsMoving)
        {
            _motion.Jump(_motion.IsPinching ? StepIndexOf(_zoom) : _motion.Target);
            ApplyZoom(_motion.Current);
        }
    }

    /// <summary>
    /// Glides to <paramref name="world"/> and the step nearest to <paramref name="zoom"/> in <paramref name="seconds"/> (sine
    /// ease in and out, the zoom in its logarithm); <paramref name="done"/> runs on arrival. The zoom is fractional only while
    /// moving and lands on its step (pixel art must not swim at rest, ADR 0010). Starts a scene if none runs.
    /// </summary>
    public void PlayShot(Vector2 world, float zoom, float seconds, Action? done = null)
    {
        BeginShots();
        _shot = new Shot(Position, ClampToMap(world, Steps[StepIndexOf(zoom)]), _zoom, StepIndexOf(zoom), Math.Max(0.01f, seconds), done);
    }

    /// <summary>Glides back to where the scene began in <paramref name="seconds"/>, then gives the camera back (following, input).</summary>
    public void EndShots(float seconds, Action? done = null)
    {
        if (_saved is not ShotState saved)
        {
            done?.Invoke();
            return;
        }

        Vector2 back = saved.Following ? ClampToMap(FollowPoint(), Steps[saved.ZoomIndex]) : saved.Position;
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
            Position = _saved.Value.Following ? ClampToMap(FollowPoint(), Steps[_saved.Value.ZoomIndex]) : _saved.Value.Position;
            Restore();
        }

        SetLetterbox(false, _barFraction, 0f);
    }

    /// <summary>
    /// The world point drawn in the middle of the screen: <see cref="Camera2D.Position"/> on the grid of <c>1/zoom</c> world
    /// pixels while the zoom rests (ADR 0031), the shake left out.
    /// </summary>
    public Vector2 DrawnCenter => Position + _snapOffset;

    /// <summary>Viewport (screen) position of a world point; the inverse of <see cref="ScreenToWorld"/>.</summary>
    public Vector2 WorldToScreen(Vector2 world) => ((world - DrawnCenter) * _zoom) + (GetViewportRect().Size / 2);

    /// <summary>World point under a viewport (screen) position.</summary>
    public Vector2 ScreenToWorld(Vector2 screen) => DrawnCenter + ((screen - (GetViewportRect().Size / 2)) / _zoom);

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

        if (_glide is not null)
        {
            StepGlide(dt);
            StepZoomMotion(dt);
            PlaceOnPixelGrid();
            return;
        }

        Vector2 pan = InputEnabled ? ReadPan() : Vector2.Zero;
        if (pan != Vector2.Zero)
        {
            _following = false;
            _zoomAnchorScreen = null;
            Position += pan * dt / _zoom;
        }
        else if (IsFollowing)
        {
            Vector2 target = FollowPoint();
            Position = Position.Lerp(target, 1f - MathF.Exp(-FollowSharpness * dt));
        }

        StepZoomMotion(dt);
        Position = ClampToMap(Position);
        PlaceOnPixelGrid();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                if (!IsOverGui())
                {
                    int steps = _wheel.Add(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1, wheel.Factor);
                    if (steps != 0 && _motion.Step(steps))
                    {
                        AnchorAt(wheel.Position);
                    }
                    else if (steps != 0)
                    {
                        AskForMap(steps);
                    }

                    GetViewport().SetInputAsHandled();
                }

                break;
            case InputEventMagnifyGesture magnify:
                if (!IsOverGui())
                {
                    Pinch(magnify.Factor, magnify.Position);
                    GetViewport().SetInputAsHandled();
                }

                break;
            case InputEventPanGesture pan:
                if (!IsOverGui())
                {
                    TrackpadScroll(pan);
                    GetViewport().SetInputAsHandled();
                }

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

    // A two-finger scroll moves the map, or (Ctrl or Cmd held, or the setting on — the modifier then moves) zooms it.
    private void TrackpadScroll(InputEventPanGesture pan)
    {
        bool zooms = UserSettings.TrackpadScrollZooms != (pan.CtrlPressed || pan.MetaPressed);
        if (zooms)
        {
            Pinch(MathF.Exp(-pan.Delta.Y * Settings.PanZoomPerUnit), pan.Position);
            return;
        }

        _following = false;
        _zoomAnchorScreen = null;
        Position = ClampToMap(Position + (pan.Delta * Settings.PanGesturePixels / _zoom));
    }

    // The drawn centre lies on the grid of 1/zoom world pixels while the zoom rests on a step (ADR 0031): every world pixel then
    // keeps its place among the screen pixels whatever the camera passed, so the art does not shimmer below zoom 1 even while
    // it pans. The logical Position stays smooth (slow drifts and pans add up); the camera's offset carries the difference.
    private void PlaceOnPixelGrid()
    {
        _snapOffset = _motion.IsMoving || _shot is not null
            ? Vector2.Zero
            : new Vector2(CameraZoomMath.SnapToPixel(Position.X, _zoom) - Position.X, CameraZoomMath.SnapToPixel(Position.Y, _zoom) - Position.Y);
        Offset = _shakeOffset + _snapOffset;
    }

    // A pinch (or a zooming scroll) holds the zoom between the steps around the point under the fingers; it settles on a step
    // once the gesture pauses (see StepZoomMotion).
    private void Pinch(float factor, Vector2 screen)
    {
        if (!_motion.IsPinching || _zoomAnchorScreen != screen)
        {
            AnchorAt(screen);
        }

        _motion.Pinch(factor);
        _sinceGesture = 0f;
        ApplyZoom(_motion.Current);
        KeepAnchor();
    }

    private void HandleKey(InputEventKey key)
    {
        switch (key.PhysicalKeycode)
        {
            case Key.F when TheatreBounds is null: // in the battle mode F is not the hero's camera (data/ui/keys.json)
                Recenter();
                break;
            case Key.Equal or Key.KpAdd:
                StepZoom(+1, PointerAnchor());
                break;
            case Key.Minus or Key.KpSubtract:
                StepZoom(-1, PointerAnchor());
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    // The cursor when it is over the viewport (the keys zoom towards it too), otherwise none: the screen centre.
    private Vector2? PointerAnchor()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        Vector2 size = GetViewportRect().Size;
        return mouse.X >= 0 && mouse.Y >= 0 && mouse.X <= size.X && mouse.Y <= size.Y ? mouse : null;
    }

    // Holds the world point under the screen point while the zoom changes; a point off the centre lets the follow target go.
    private void AnchorAt(Vector2? screen)
    {
        Vector2 half = GetViewportRect().Size / 2;
        Vector2 anchor = screen ?? half;
        if (screen is not null && IsFollowing && anchor.DistanceTo(half) > 0.5f)
        {
            _following = false;
        }

        _zoomAnchorScreen = anchor;
        _zoomAnchorWorld = ScreenToWorld(anchor);
    }

    // One frame of the zoom: the wheel's part step fades, a paused pinch settles, the glide goes on with the anchor held.
    private void StepZoomMotion(float dt)
    {
        _wheel.Tick(dt);
        if (_motion.IsPinching)
        {
            _sinceGesture += dt;
            if (_sinceGesture < Settings.PinchSettleSeconds)
            {
                return;
            }

            _motion.Settle(Settings.PinchCommitShare);
        }

        if (!_motion.IsMoving)
        {
            _zoomAnchorScreen = null;
            return;
        }

        ApplyZoom(_motion.Advance(dt));
        KeepAnchor();
        if (!_motion.IsMoving)
        {
            _zoomAnchorScreen = null;
        }
    }

    private void KeepAnchor()
    {
        // Zooming around the screen centre while following keeps the target in the middle: the follow moves the camera.
        if (_zoomAnchorScreen is not Vector2 anchor || IsFollowing)
        {
            return;
        }

        Vector2 size = GetViewportRect().Size;
        Position = new Vector2(
            CameraZoomMath.CenterForAnchor(_zoomAnchorWorld.X, anchor.X, size.X, _zoom),
            CameraZoomMath.CenterForAnchor(_zoomAnchorWorld.Y, anchor.Y, size.Y, _zoom));
    }

    private void ApplyZoom(float zoom)
    {
        _zoom = zoom;
        Zoom = new Vector2(_zoom, _zoom);
    }

    // Wheel and gesture events over a control that takes the mouse (Stop or Pass) belong to the interface, not to the map.
    private bool IsOverGui() => GetViewport().GuiGetHoveredControl() is { MouseFilter: not Control.MouseFilterEnum.Ignore };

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
            _shakeOffset = new Vector2(MathF.Round(_noise.GetNoise2D(_shakeTime, 0f) * amount), MathF.Round(_noise.GetNoise2D(0f, _shakeTime) * amount)) / _zoom;
        }
        else
        {
            _shakeOffset = Vector2.Zero;
        }

        Offset = _shakeOffset + _snapOffset;

        if (!Mathf.IsEqualApprox(_barShown, _barTarget))
        {
            _barShown = float.IsPositiveInfinity(_barSpeed) ? _barTarget : Mathf.MoveToward(_barShown, _barTarget, _barSpeed * dt);
            PlaceBars();
        }
    }

    // One frame of a glide: sine ease in and out of the position and the zoom (in its logarithm); on arrival the zoom lands on its step.
    private void StepShot(float dt)
    {
        Shot shot = _shot!;
        shot.Elapsed += dt;
        float t = Math.Clamp(shot.Elapsed / shot.Seconds, 0f, 1f);
        float eased = -(MathF.Cos(MathF.PI * t) - 1f) / 2f;
        float target = Steps[shot.ZoomIndex];
        _zoom = CameraZoomMath.LogLerp(shot.FromZoom, target, eased);
        Position = ClampToMap(shot.From.Lerp(shot.To, eased));
        if (t >= 1f)
        {
            _zoom = target;
            _motion.Jump(shot.ZoomIndex);
            _shot = null;
        }

        Zoom = new Vector2(_zoom, _zoom);
        PlaceOnPixelGrid();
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
        _motion.Jump(saved.ZoomIndex);
        ApplyZoom(_motion.Current);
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

    private static CameraFile LoadSettings()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{CameraFile.Folder}/{CameraFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        try
        {
            if (text.Length > 0)
            {
                return CameraFile.Parse(text);
            }

            GD.PushError($"Camera: cannot read {path}; the camera rests on zoom 1 alone.");
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            GD.PushError($"Camera: {path} is invalid ({e.Message}); the camera rests on zoom 1 alone.");
        }

        return new CameraFile([1f], 1f, 0.25f, 0.25f, 0.15f, 0.5f, 20f, 0.05f, 0f, 0f, 0f, 8);
    }

    // Keeps the centre inside the map diamond at the zoom now.
    private Vector2 ClampToMap(Vector2 world) => ClampToMap(world, _zoom);

    // Keeps the centre inside the map diamond; below zoom 1 also so far inside that the void beyond the edge stays within
    // EdgeVoidShare of the screen (ADR 0031).
    private Vector2 ClampToMap(Vector2 world, float zoom)
    {
        if (_mapSize <= 0)
        {
            return world;
        }

        float halfWidth = IsoProjection.HalfWidth * _mapSize;
        float halfHeight = IsoProjection.HalfHeight * _mapSize;
        var middle = new Vector2(IsoProjection.HalfWidth, halfHeight);
        Vector2 size = IsInsideTree() ? GetViewportRect().Size : Vector2.Zero;
        float limit = CameraZoomMath.CenterLimit(zoom, Steps[0], size.X, size.Y, halfWidth, halfHeight, Settings.EdgeVoidShare);
        (float dx, float dy) = CameraZoomMath.ClampToDiamond(world.X - middle.X, world.Y - middle.Y, halfWidth, halfHeight, limit);
        Vector2 clamped = middle + new Vector2(dx, dy);
        if (TheatreBounds is { } theatre && _glide is null)
        {
            // Iteration 2 (Б22): in the battle mode the centre also stays over the theatre (the glide in starts outside it).
            (float x, float y) = BattleModeRules.Clamp(clamped.X, clamped.Y, theatre);
            clamped = new Vector2(x, y);
        }

        return clamped;
    }
}
