using Core.Buildings;
using Core.DevConsole;
using Core.Fog;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using Core.WorldGen;
using Game.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>
/// Minimap (FR-WORLD-12, FR-UI-01): the map as a diamond like the world view, one texel per tile, coloured by biome
/// and height, black where unknown and dimmed where only explored. Draws the start, points of interest and settlement
/// sites on explored tiles and the camera rectangle. A drag moves the camera; a click or the key M opens the big map
/// (<see cref="MapWindow"/>, <see cref="ToggleExpanded"/>) with names, a legend, zoom and pan. Only chunks whose fog
/// changed are recoloured. Scene: <c>res://World/MinimapView.tscn</c> (anchored bottom-right).
/// </summary>
public partial class MinimapView : Control
{
    /// <summary>Path of the scene.</summary>
    public const string ScenePath = "res://World/MinimapView.tscn";

    private const float Padding = 6f;
    private const float DragThreshold = 4f;
    private const float ExploredFactor = 0.55f;

    // The marks and names follow the simulation in steps of this many ticks (10 ticks = one second at 10 Hz and normal speed).
    private const long MarkStretchTicks = 10;

    /// <summary>Zoom from which the names of ruins and chests appear on the big map (settlements, lairs and the start always do).</summary>
    public const float MinorLabelZoom = 3f;

    private static readonly Color _meadow = Color.FromHtml("#7FB069");
    private static readonly Color _forest = Color.FromHtml("#3E7B4F");
    private static readonly Color _mountain = Color.FromHtml("#8A8D91");
    private static readonly Color _wasteland = Color.FromHtml("#C2A878");
    private static readonly Color _water = Color.FromHtml("#3A6EA5");
    private static readonly Color _river = Color.FromHtml("#5B8FD0");
    private static readonly Color _background = new(0.05f, 0.05f, 0.07f, 0.85f);
    private static readonly Color _frame = new(0.75f, 0.72f, 0.62f, 0.9f);
    private static readonly Color _startColor = new(1f, 0.85f, 0.2f);
    private static readonly Color _cameraColor = new(1f, 1f, 1f, 0.9f);
    private static readonly Color _raidColor = new(1f, 0.2f, 0.15f);

    private readonly byte[] _chunkStates = new byte[ChunkCoord.Size * ChunkCoord.Size];
    private SimulationHolder? _holder;
    private WorldCamera? _camera;
    private Image? _image;
    private ImageTexture? _texture;
    private byte[] _baseColors = [];
    private byte[] _pixels = [];
    private long[] _drawnVersions = [];
    private Rect2 _lastCameraRect;
    private long _lastStretch = -1;
    private CameraFrameLayer? _frameLayer;
    private bool _raidShown;
    private MapWindow? _window;
    private Vector2 _pressAt;
    private bool _dragging;
    private readonly List<MinimapMark> _marks = [];
    private long _marksStretch = -1;
    private Simulation? _marksOf;
    private readonly List<MapArmy> _armies = [];

    /// <summary>
    /// Step 4 wave 4.9 (A3-17, UX-28): the armies on the way the map draws now — the hero's travel, the campaign off the map and the columns
    /// of raids on tiles the player sees — read once a stretch of game time like the marks.
    /// </summary>
    public IReadOnlyList<MapArmy> Armies
    {
        get
        {
            RefreshMarks();
            return _armies;
        }
    }

    // Q19: the colours of the marks of the fighters and of the problems.
    private static readonly Color _ownColor = new(0.4f, 0.68f, 1f);
    private static readonly Color _heroColor = new(1f, 0.93f, 0.6f);
    private static readonly Color _problemColor = new(0.98f, 0.72f, 0.18f);

    /// <summary>
    /// Q19 (UX-27): orders the selected fighters to a tile (the game root sets it to the army control's move); returns true
    /// when an order went out. A right click on the minimap calls it; null or false: the right click does nothing.
    /// </summary>
    public Func<int, int, bool>? OrderAt { get; set; }

    /// <summary>Q19: the marks of the fighters, the enemies and the problems drawn now (refreshed once a stretch of game time).</summary>
    public IReadOnlyList<MinimapMark> Marks
    {
        get
        {
            RefreshMarks();
            return _marks;
        }
    }

    /// <summary>Q19: the order of a right click at minimap-local <paramref name="local"/>; true when one went out.</summary>
    public bool OrderFrom(Vector2 local)
    {
        if (OrderAt is null || Simulation?.World is not { } world)
        {
            return false;
        }

        Vector2 at = MinimapToWorld(local);
        return MinimapMarks.TileAt((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), world.Size) is { } tile && OrderAt(tile.X, tile.Y);
    }

    /// <summary>The bound simulation, or null.</summary>
    public Simulation? Simulation { get; private set; }

    /// <summary>
    /// Queues a player command (the game root sets it to the host's <c>Send</c>); the big map's travel panel sends
    /// <see cref="TravelCommand"/> through it (M5 slice C5). Null: commands are dropped.
    /// </summary>
    public Action<ISimCommand>? Send { get; set; }

    /// <summary>Number of names the last big map draw placed (statistics, tests).</summary>
    public int LabelsDrawn { get; private set; }

    /// <summary>Number of texture uploads since binding (statistics, tests).</summary>
    public int UploadCount { get; private set; }

    /// <summary>
    /// Shows the map of <paramref name="simulation"/>. <paramref name="camera"/> is the camera to draw and move; when
    /// null the viewport's current camera is used if it is a <see cref="WorldCamera"/>.
    /// </summary>
    public void Bind(Simulation simulation, WorldCamera? camera = null)
    {
        ArgumentNullException.ThrowIfNull(simulation);
        _holder = null;
        _camera = camera;
        BindSimulation(simulation);
    }

    /// <summary>Like <see cref="Bind(Simulation, WorldCamera)"/>, following the holder when its simulation is replaced.</summary>
    public void Bind(SimulationHolder holder, WorldCamera? camera = null)
    {
        ArgumentNullException.ThrowIfNull(holder);
        _holder = holder;
        _camera = camera;
        BindSimulation(holder.Current);
    }

    /// <summary>Stops showing the map.</summary>
    public void Unbind()
    {
        if (_window is not null)
        {
            ToggleExpanded();
        }

        _holder = null;
        Simulation = null;
        _texture = null;
        _image = null;
        QueueRedraw();
        _frameLayer?.QueueRedraw();
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = ExpandHintKey;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        ClipContents = true;
        _frameLayer = new CameraFrameLayer(this);
        AddChild(_frameLayer);
    }

    public override void _Notification(int what)
    {
        // The corner hint is the only text of the map layer that follows the language.
        if (what == NotificationTranslationChanged)
        {
            QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        if (_holder is not null && !ReferenceEquals(_holder.Current, Simulation))
        {
            BindSimulation(_holder.Current);
        }

        if (Simulation?.World is null)
        {
            return;
        }

        // The map layer (texture, marks, names) is redrawn when the fog changed, when a new stretch of game time began, or while
        // a raid pulses; a camera move only redraws the thin frame child (iteration 2, W1B-1: it used to redraw 459 marks per move).
        bool changed = Refresh();
        long stretch = Simulation.Tick / MarkStretchTicks;
        bool raid = RaidMarks(Simulation, null) > 0;
        bool layerChanged = changed || stretch != _lastStretch || raid || _raidShown;
        _lastStretch = stretch;
        _raidShown = raid;
        if (layerChanged)
        {
            QueueRedraw();
        }

        Rect2 rect = ResolveCamera()?.VisibleWorldRect ?? default;
        bool cameraMoved = rect != _lastCameraRect;
        _lastCameraRect = rect;
        if (cameraMoved)
        {
            _frameLayer?.QueueRedraw();
        }

        if (layerChanged || cameraMoved)
        {
            _window?.Redraw();
        }
    }

    /// <summary>
    /// The announced raids against the player that have not arrived yet: their entry tile and how many fighters the messenger
    /// counted (wave 2b: the minimap shows the size beside the entry ring).
    /// </summary>
    public static IEnumerable<(int Tile, int Fighters)> AnnouncedForces(Simulation? sim)
    {
        if (sim?.World is not { } world)
        {
            yield break;
        }

        foreach (Core.Factions.PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Core.Buildings.Building.PlayerSettlement && party.State is Core.Factions.PartyState.Gathering or Core.Factions.PartyState.Marching
                && sim.Tick >= party.WarnTick && party.EntryTile >= 0)
            {
                yield return (party.EntryTile, party.Composition.Sum(c => c.Count));
            }
        }
    }

    /// <summary>
    /// The raid marks of <paramref name="sim"/> (M4 slice C3): the entry tile of every announced raid against the player that
    /// has not arrived yet, and every fighter of a raid on the map; each is passed to <paramref name="mark"/> (tile, true for
    /// an entry) when given. Returns the number of marks.
    /// </summary>
    public static int RaidMarks(Simulation? sim, Action<int, bool>? mark)
    {
        if (sim?.World is not { } world)
        {
            return 0;
        }

        int count = 0;
        foreach (Core.Factions.PartyRecord party in world.Factions.Parties)
        {
            if (party.Target != Core.Buildings.Building.PlayerSettlement)
            {
                continue;
            }

            if (party.State is Core.Factions.PartyState.Gathering or Core.Factions.PartyState.Marching && sim.Tick >= party.WarnTick && party.EntryTile >= 0)
            {
                mark?.Invoke(party.EntryTile, true);
                count++;
            }
            else if (party.State is Core.Factions.PartyState.Engaged or Core.Factions.PartyState.Retreating)
            {
                foreach (Core.Entities.EntityId member in Core.Raids.RaidTactics.MembersOf(world, party.Id))
                {
                    if (sim.Positions.TryGet(member, out Core.Entities.Position p))
                    {
                        mark?.Invoke((p.TileY * world.Size) + p.TileX, false);
                        count++;
                    }
                }
            }
        }

        return count;
    }

    /// <summary>Recolours chunks whose fog changed and uploads the texture if anything changed.</summary>
    /// <returns>True when the texture was uploaded.</returns>
    public bool Refresh()
    {
        GameWorld? world = Simulation?.World;
        if (world is null)
        {
            return false;
        }

        FogOfWar fog = world.Fog;
        ReadOnlySpan<long> versions = fog.ChunkVersions;
        int perSide = fog.ChunksPerSide;
        int size = fog.Size;
        bool changed = false;
        for (int c = 0; c < versions.Length; c++)
        {
            if (versions[c] == _drawnVersions[c])
            {
                continue;
            }

            _drawnVersions[c] = versions[c];
            changed = true;
            var coord = new ChunkCoord(c % perSide, c / perSide);
            fog.CopyStates(coord, _chunkStates);
            int x0 = coord.X * ChunkCoord.Size;
            int y0 = coord.Y * ChunkCoord.Size;
            for (int ly = 0; ly < ChunkCoord.Size; ly++)
            {
                for (int lx = 0; lx < ChunkCoord.Size; lx++)
                {
                    int tile = ((y0 + ly) * size) + x0 + lx;
                    WritePixel(tile, (FogState)_chunkStates[(ly * ChunkCoord.Size) + lx]);
                }
            }
        }

        if (!changed)
        {
            return false;
        }

        if (_image is null || _texture is null)
        {
            _image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, _pixels);
            _image.GenerateMipmaps();
            _texture = ImageTexture.CreateFromImage(_image);
        }
        else
        {
            _image.SetData(size, size, false, Image.Format.Rgba8, _pixels);
            _image.GenerateMipmaps();
            _texture.Update(_image);
        }

        UploadCount++;
        return true;
    }

    /// <summary>Colour of a tile in the texture for a fog state (unknown is black).</summary>
    public Color GetTileColor(int x, int y)
    {
        if (_image is null || Simulation?.World is null)
        {
            return Colors.Black;
        }

        int i = ((y * Simulation.World.Size) + x) * 4;
        return Color.Color8(_pixels[i], _pixels[i + 1], _pixels[i + 2], _pixels[i + 3]);
    }

    /// <summary>Minimap-local point of a world point.</summary>
    public Vector2 WorldToMinimap(Vector2 world) => Layout().ToLocal(world);

    /// <summary>World point of a minimap-local point.</summary>
    public Vector2 MinimapToWorld(Vector2 local) => Layout().ToWorld(local);

    /// <summary>True while the big map is open over the screen.</summary>
    public bool IsExpanded => _window is not null;

    /// <summary>The big map, or null while it is closed.</summary>
    public MapWindow? Window => _window;

    /// <summary>Raised when the big map opens or closes.</summary>
    public event Action<bool>? ExpandedChanged;

    /// <summary>
    /// Opens the big map (about 85% of the screen, centred, the rest dimmed) or closes it. In the big map the wheel zooms,
    /// a drag pans, a click centres the camera there and closes it; Esc, M or a click on the dimmed rest closes it.
    /// </summary>
    public void ToggleExpanded()
    {
        if (_window is not null)
        {
            // UI v2 wave 5: the hub's panes (the army, the factions) outlive the window; they go back to their parking first.
            _window.ReleaseParts();
            _window.QueueFree();
            _window = null;
            ExpandedChanged?.Invoke(false);
            return;
        }

        if (Simulation?.World is null)
        {
            return;
        }

        // UI v2 wave 5: the hub stands under the interface root (its scale, the hub frame's place), not clipped by the minimap's slot.
        _window = new MapWindow(this) { Name = "MapWindow" };
        ((Node?)UiRoot.Of(this) ?? this).AddChild(_window);
        ExpandedChanged?.Invoke(true);
    }

    /// <summary>
    /// The panes of the window «Мир» that live outside the window (UI v2 wave 5): the window adopts them while open and gives them back
    /// to <see cref="WorldHubParts.Parking"/> when it closes. Null: the window shows the map and the dossier only.
    /// </summary>
    public WorldHubParts? Parts { get; set; }

    /// <summary>Opens the window «Мир» when it is closed (an open one stays).</summary>
    public void OpenWorld()
    {
        if (_window is null)
        {
            ToggleExpanded();
        }
    }

    /// <summary>
    /// Step 4 wave 4.9 (UX-28, P-337): the world camera zoomed out past its widest step; the window «Мир» opens (nothing when it is open or
    /// the battle mode holds the screen) and comes up out of the world over <c>camera.json</c>'s <c>mapFadeSeconds</c>.
    /// </summary>
    public void OpenWorldByZoom()
    {
        if (_window is not null)
        {
            return;
        }

        OpenWorld();
        _window?.FadeIn(WorldCamera.Settings.MapFadeSeconds);
    }

    /// <summary>
    /// Step 4 wave 4.9 (UX-28): the map zoomed in past its closest zoom: the camera goes to <paramref name="world"/> on its widest step and
    /// the window closes — the city comes back where the player was looking.
    /// </summary>
    public void CloseToCity(Vector2 world)
    {
        if (ResolveCamera() is { } camera)
        {
            camera.CenterOnWorld(world);
            camera.SetZoom(WorldCamera.Steps[0]);
        }

        if (_window is not null)
        {
            ToggleExpanded();
        }
    }

    /// <summary>Centres the camera on a world point (the big map's click).</summary>
    public void CenterCamera(Vector2 world) => ResolveCamera()?.CenterOnWorld(world);

    public override void _GuiInput(InputEvent @event)
    {
        if (Simulation?.World is null)
        {
            return;
        }

        // A click opens the big map; a drag moves the camera like before.
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _pressAt = press.Position;
                _dragging = false;
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Left) != 0:
                if (!_dragging && motion.Position.DistanceTo(_pressAt) > DragThreshold)
                {
                    _dragging = true;
                }

                if (_dragging)
                {
                    CenterCamera(MinimapToWorld(motion.Position));
                }

                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                if (!_dragging)
                {
                    ToggleExpanded();
                }

                _dragging = false;
                AcceptEvent();
                break;

            // Q19: a right click sends the selected fighters there (nothing else uses the right button over the minimap).
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } order:
                OrderFrom(order.Position);
                AcceptEvent();
                break;
        }
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.M, CtrlPressed: false, AltPressed: false, MetaPressed: false }
            && Simulation?.World is not null && IsVisibleInTree())
        {
            ToggleExpanded();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), _background);
        DrawMapOn(this, Layout(), detailed: false, cameraFrame: false);
        DrawRect(new Rect2(Vector2.Zero, Size), _frame with { A = 0.5f }, filled: false, width: 1f);
        if (Simulation?.World is not null)
        {
            // UI v2 wave 8 (01_town): the caps label «ОКРЕСТНОСТИ» with the key cap M in the corner, in the HUD's caps type over a
            // dark outline; «Карта: клик или M» is the tooltip.
            Font font = Ui.UiTheme.FontOf(Tok.Label) ?? ThemeDB.FallbackFont;
            int size = Tok.Label.Size;
            string title = Tr(TitleKey).ToUpperInvariant();
            float ascent = font.GetAscent(size);
            var at = new Vector2(Padding + Tok.SpaceXs, Padding + Tok.SpaceXs + ascent);
            DrawStringOutline(font, at, title, HorizontalAlignment.Left, -1, size, Tok.SpaceXs, Tok.LineDark with { A = 0.85f });
            DrawString(font, at, title, HorizontalAlignment.Left, -1, size, Tok.HudMuted);
            float width = font.GetStringSize(title, HorizontalAlignment.Left, -1, size).X;
            int side = Tok.KeyCapSize;
            var cap = new Rect2(at.X + width + Tok.SpaceS, at.Y - ascent + ((font.GetHeight(size) - side) / 2), side, side);
            HudDraw.Round(this, cap, HudDraw.Hud.KeyBg, radius: 2);
            HudDraw.Ring(this, cap, HudDraw.Hud.KeyLine, radius: 2);
            if (Ui.UiTheme.FontOf(Tok.KeyCap) is { } keyFont)
            {
                HudDraw.CenteredText(this, keyFont, Tok.KeyCap.Size, "M", cap, HudDraw.Hud.KeyText);
            }
        }
    }

    /// <summary>Key of the minimap's caps label («Окрестности»).</summary>
    public const string TitleKey = "ui.map.minimap_title";

    /// <summary>
    /// Draws the map onto <paramref name="canvas"/> (during its draw) with <paramref name="layout"/>: the fog-coloured texture,
    /// the map's outline, settlement sites, points of interest, the start, raids and the camera frame; with
    /// <paramref name="detailed"/> also the names of the places (the big map). The camera frame is drawn unless
    /// <paramref name="cameraFrame"/> is false (the minimap draws it on a layer of its own, see <see cref="CameraFrameLayer"/>).
    /// </summary>
    public void DrawMapOn(CanvasItem canvas, MapLayout layout, bool detailed, float zoom = 1f, bool cameraFrame = true)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        GameWorld? world = Simulation?.World;
        if (world is null || _texture is null)
        {
            return;
        }

        int size = world.Size;
        float a = IsoProjection.HalfWidth * layout.Scale;
        float b = IsoProjection.HalfHeight * layout.Scale;
        Vector2 top = layout.ToLocal(new Vector2(layout.WorldMin.X + (IsoProjection.HalfWidth * size), 0));

        // Texel (i, j) covers tile-space [i, i+1) x [j, j+1): x' = a(i - j) + top.x, y' = b(i + j) + top.y.
        canvas.DrawSetTransformMatrix(new Transform2D(new Vector2(a, b), new Vector2(-a, b), top));
        canvas.DrawTexture(_texture, Vector2.Zero);
        canvas.DrawSetTransformMatrix(Transform2D.Identity);

        Vector2 right = top + new Vector2(a * size, b * size);
        Vector2 bottom = top + new Vector2(0, 2 * b * size);
        Vector2 left = top + new Vector2(-a * size, b * size);
        canvas.DrawPolyline([top, right, bottom, left, top], _frame, detailed ? 2f : 1f);

        float k = detailed ? 2f : 1f;
        Font font = ThemeDB.FallbackFont;
        List<MapMarker> markers = CollectMarkers(layout, detailed);

        // Markers of the important categories are first in the list, so they are drawn last (on top).
        for (int i = markers.Count - 1; i >= 0; i--)
        {
            MapMarker marker = markers[i];
            if (marker.Shape == MarkShape.Dot)
            {
                DrawMarker(canvas, marker.At, marker.Radius * k, marker.Color);
                if (detailed && marker.Layer == MapLayer.Start && FamilyArmsStore.Current is { } family)
                {                    // Step 4 wave 4.8 (VIS-15): the family's banner over the player's own town on the big map.
                    FamilyShield.Draw(canvas, marker.At + new Vector2(0, -(marker.Radius * k) - 9f), 13f, family);
                }

                continue;
            }

            DrawTent(canvas, marker.At, marker.Radius * k, marker.Color, marker.Shape == MarkShape.Ashes);

            // The clan's shield over a stand standing (the big map only): the same arms the camp bears, so the stand is told from any camp.
            if (detailed && marker.Arms is { } arms && marker.Shape == MarkShape.Tent)
            {
                ClanShield.Draw(canvas, marker.At + new Vector2(0, -(marker.Radius * k) - 9f), 11f, arms);
            }
        }

        // Names go in priority order and are skipped where they would cover a name already placed; the minor categories get
        // names only when zoomed in. Text size never follows the zoom.
        // Step 4 wave 4.1 (P-324): a name never covers another place's tent and shield either (a camp's or a stand's): it goes above its mark,
        // else below it, else not at all.
        LabelsDrawn = 0;
        if (detailed)
        {
            var placed = new List<Rect2>();
            var icons = new Rect2?[markers.Count];
            for (int i = 0; i < markers.Count; i++)
            {
                icons[i] = IconRect(markers[i], k, detailed);
            }

            for (int i = 0; i < markers.Count; i++)
            {
                MapMarker marker = markers[i];
                if ((marker.Major || zoom >= MinorLabelZoom)
                    && DrawName(canvas, font, marker.At, marker.Radius * k, canvas.Tr(marker.LabelKey), placed,
                        icons.Where((r, j) => (j != i || marker.Layer == MapLayer.Start) && r is not null).Select(r => r!.Value))) // the own town's name keeps off its banner too
                {
                    LabelsDrawn++;
                }
            }
        }

        // Raids (M4): where an announced raid will enter (a pulsing ring) and the raiders on the map.
        float pulse = (4f + (2f * (float)Math.Abs(Math.Sin(Time.GetTicksMsec() / 250.0)))) * k;
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.Raids))
        {
            RaidMarks(Simulation, (tile, entry) =>
            {
                Vector2 at = layout.ToLocal(TileCenter(tile % size, tile / size));
                if (entry)
                {
                    canvas.DrawArc(at, pulse, 0, Mathf.Tau, 16, _raidColor, 2f);
                    DrawMarker(canvas, at, 2.5f * k, _raidColor);
                }
                else
                {
                    canvas.DrawCircle(at, 1.5f * k, _raidColor);
                }
            });

            // Wave 2b: the announced raid's size beside its entry, and the wall the sentinel names (an amber diamond).
            Font small = ThemeDB.FallbackFont;
            foreach ((int tile, int fighters) in AnnouncedForces(Simulation))
            {
                Vector2 at = layout.ToLocal(TileCenter(tile % size, tile / size)) + new Vector2(pulse + 2, 4);
                string text = fighters.ToString(System.Globalization.CultureInfo.InvariantCulture);
                canvas.DrawStringOutline(small, at, text, HorizontalAlignment.Left, -1, 12, 4, Colors.Black);
                canvas.DrawString(small, at, text, HorizontalAlignment.Left, -1, 12, _raidColor);
            }

            if (Simulation is { } shown && Ui.RaidPanel.SentinelSpot(shown) is { } spot)
            {
                Vector2 at = layout.ToLocal(TileCenter(spot.WallTile % size, spot.WallTile / size));
                float r = 3f * k;
                Vector2[] diamond = [at + new Vector2(0, -r - 1), at + new Vector2(r + 1, 0), at + new Vector2(0, r + 1), at + new Vector2(-r - 1, 0)];
                canvas.DrawColoredPolygon(diamond, Colors.Black);
                Vector2[] inner = [at + new Vector2(0, -r), at + new Vector2(r, 0), at + new Vector2(0, r), at + new Vector2(-r, 0)];
                canvas.DrawColoredPolygon(inner, Ui.UiTheme.Warn);
            }
        }

        // Step 3b (A2-01, A2-06): the raid's trail where explored, and the scout on it with the way he walked, with the raids.
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.Raids))
        {
            DrawTrack(canvas, layout, size, k, detailed);
            DrawSearch(canvas, layout, size, k, detailed);
        }

        // Q19 (UX-27): the problems of the town, the player's fighters, the enemies it sees and the hero on top.
        DrawFighterMarks(canvas, layout, size, k, detailed);
        DrawArmies(canvas, layout, size, k, detailed);

        // The caravan standing at the storage (M5 slice C2): a gold diamond, with the settlement's markers.
        if ((!detailed || UserSettings.IsMapLayerShown(MapLayer.Start)) && CaravanTile(world) is int caravan)
        {
            Vector2 at = layout.ToLocal(TileCenter(caravan % size, caravan / size));
            float r = 3f * k;
            Vector2[] diamond = [at + new Vector2(0, -r - 1), at + new Vector2(r + 1, 0), at + new Vector2(0, r + 1), at + new Vector2(-r - 1, 0)];
            canvas.DrawColoredPolygon(diamond, Colors.Black);
            canvas.DrawColoredPolygon([at + new Vector2(0, -r), at + new Vector2(r, 0), at + new Vector2(0, r), at + new Vector2(-r, 0)], CaravanColor);
        }

        if (cameraFrame)
        {
            DrawCameraFrame(canvas, layout, detailed ? 2f : 1f);
        }
    }

    // The rectangle of the world the camera shows.
    private void DrawCameraFrame(CanvasItem canvas, MapLayout layout, float width)
    {
        if (ResolveCamera() is WorldCamera camera)
        {
            Rect2 view = camera.VisibleWorldRect;
            Vector2 p0 = layout.ToLocal(view.Position);
            Vector2 p1 = layout.ToLocal(view.End);
            canvas.DrawRect(new Rect2(p0, p1 - p0), _cameraColor, filled: false, width: width);
        }
    }

    // Q19: the marks follow the simulation in the same stretches as the other marks (one read of Core per stretch, however
    // often the big map is redrawn).
    private void RefreshMarks()
    {
        if (Simulation is not { World: not null } sim)
        {
            _marks.Clear();
            _armies.Clear();
            return;
        }

        long stretch = sim.Tick / MarkStretchTicks;
        if (stretch != _marksStretch || !ReferenceEquals(sim, _marksOf))
        {
            _marksStretch = stretch;
            _marksOf = sim;
            MinimapMarks.Collect(sim, _marks);
            _armies.Clear();
            _armies.AddRange(MapArmyRules.Seen(sim));
        }
    }

    // Step 4 wave 4.9 (A3-17, UX-28): the armies on their way — the route still to go as a dashed line, the place it goes to, the banner with
    // its number where the army stands now; a column of the enemy (on a tile the player sees) is red and goes to the settlement's entry.
    private void DrawArmies(CanvasItem canvas, MapLayout layout, int size, float k, bool detailed)
    {
        RefreshMarks();
        bool enemies = !detailed || UserSettings.IsMapLayerShown(MapLayer.Raids);
        double clock = Time.GetTicksMsec() / 1000.0;
        foreach (MapArmy army in _armies)
        {
            // The player's own armies are always on the map (no layer hides them); a column of the enemy follows the layer of the raids.
            if (army.Kind == MapArmyKind.Enemy && !enemies)
            {
                continue;
            }

            Vector2 At(int tile) => layout.ToLocal(TileCenter(tile % size, tile / size));
            Color color = ArmyBanner.LineColor(army.Kind);
            IReadOnlyList<int> ahead = army.Remaining(size);
            for (int i = 1; i < ahead.Count; i++)
            {
                canvas.DrawDashedLine(At(ahead[i - 1]), At(ahead[i]), color, 1.6f * k, 4f * k);
            }

            if (army.Kind != MapArmyKind.Enemy)
            {
                Vector2 end = At(army.ToTile);
                canvas.DrawArc(end, 4.5f * k, 0, Mathf.Tau, 18, color, 1.4f * k);
                canvas.DrawCircle(end, 1.4f * k, color);
            }

            // Step 4 wave 4.10 (A3-19): the campaign's banner carries the two stripes of its train (food, siege stock).
            WagonStripes? stripes = army.Kind == MapArmyKind.Campaign && _marksOf is { } sim ? WagonRules.StripesOf(sim) : null;
            // Step 4, wave 4.15 (A3-04): and the pips of its stages above the flag.
            CampaignPlan? plan = null;
            int stages = 0;
            if (army.Kind == MapArmyKind.Campaign && _marksOf is { World: { } world } of && CampaignRules.TryGet(world, out Core.Factions.PartyRecord party) && party.Plan is { } p)
            {
                plan = p;
                stages = CampaignPlanRules.StagesOf(of, party.Target).Count;
            }

            ArmyBanner.Draw(canvas, At(army.Tile), detailed ? 30f : 16f, army, clock, stripes, plan, stages);
        }
    }

    // Q19: an amber triangle at a building that stands still, a red cross at a breach, blue dots for the player's fighters,
    // red dots for the enemies it sees, the hero a pale gold dot on top. On the big map the fighters and the problems follow
    // the layers of the settlement (the player's own) and of the raids (the enemies).
    private void DrawFighterMarks(CanvasItem canvas, MapLayout layout, int size, float k, bool detailed)
    {
        RefreshMarks();
        bool own = !detailed || UserSettings.IsMapLayerShown(MapLayer.Start);
        bool enemies = !detailed || UserSettings.IsMapLayerShown(MapLayer.Raids);
        foreach (MinimapMarkKind pass in new[] { MinimapMarkKind.Problem, MinimapMarkKind.Breach, MinimapMarkKind.Own, MinimapMarkKind.Enemy, MinimapMarkKind.Hero })
        {
            if (pass == MinimapMarkKind.Enemy ? !enemies : !own)
            {
                continue;
            }

            foreach (MinimapMark mark in _marks)
            {
                if (mark.Kind != pass)
                {
                    continue;
                }

                Vector2 at = layout.ToLocal(TileCenter(mark.Tile % size, mark.Tile / size));
                switch (pass)
                {
                    case MinimapMarkKind.Problem:
                        float r = 2.5f * k;
                        Vector2[] outer = [at + new Vector2(0, -r - 1.5f), at + new Vector2(r + 1.5f, r + 0.5f), at + new Vector2(-r - 1.5f, r + 0.5f)];
                        canvas.DrawColoredPolygon(outer, Colors.Black);
                        canvas.DrawColoredPolygon([at + new Vector2(0, -r), at + new Vector2(r, r - 0.5f), at + new Vector2(-r, r - 0.5f)], _problemColor);
                        break;
                    case MinimapMarkKind.Breach:
                        float c = 2.5f * k;
                        canvas.DrawLine(at - new Vector2(c, c), at + new Vector2(c, c), Colors.Black, 2.5f * k);
                        canvas.DrawLine(at + new Vector2(-c, c), at + new Vector2(c, -c), Colors.Black, 2.5f * k);
                        canvas.DrawLine(at - new Vector2(c, c), at + new Vector2(c, c), _raidColor, 1.2f * k);
                        canvas.DrawLine(at + new Vector2(-c, c), at + new Vector2(c, -c), _raidColor, 1.2f * k);
                        break;
                    case MinimapMarkKind.Hero:
                        DrawMarker(canvas, at, 2.2f * k, _heroColor);
                        break;
                    default:
                        DrawMarker(canvas, at, 1.3f * k, pass == MinimapMarkKind.Own ? _ownColor : _raidColor);
                        break;
                }
            }
        }
    }

    // Step 3b: faint dots at the explored marks of the last raid's trail; for every scout on it the dashed way he walked and his token,
    // coloured by what he does (a ring while he circles, a cross when wounded, a diamond when he found the camp; step 3b, wave 3б.13: a double
    // ring and, on the big map, «наблюдает» while he watches a place).
    private void DrawTrack(CanvasItem canvas, MapLayout layout, int size, float k, bool detailed)
    {
        if (Simulation is not { } sim)
        {
            return;
        }

        Vector2 At(int tile) => layout.ToLocal(TileCenter(tile % size, tile / size));

        // Step 3b wave 3б.3 (WLD-11): the war paths worn by the raids of a camp, a brown dashed line over the explored tiles, under the trail's marks.
        foreach (IReadOnlyList<int> run in MinimapMarks.WornWarPaths(sim))
        {
            for (int i = 1; i < run.Count; i++)
            {
                canvas.DrawDashedLine(At(run[i - 1]), At(run[i]), _warPathColor, 1.4f * k, 4f * k);
            }
        }

        foreach ((int mark, int strength) in MinimapMarks.TrailMarksSeen(sim))
        {
            // A fresh mark at the trail colour's full alpha, a cold one barely there.
            float alpha = 0.15f + (0.7f * Math.Clamp(strength, 0, 1000) / 1000f);
            canvas.DrawCircle(At(mark), 1.2f * k, _trailColor with { A = alpha });
        }

        foreach (MinimapScout scout in MinimapMarks.Scouts(sim))
        {
            for (int i = 1; i < scout.Path.Count; i++)
            {
                canvas.DrawDashedLine(At(scout.Path[i - 1]), At(scout.Path[i]), _scoutColor, 1f * k, 3f * k);
            }

            Vector2 at = At(scout.Tile);
            Color color = ScoutColor(scout.Mode);
            DrawMarker(canvas, at, 2f * k, color);
            float r = 2f * k;
            switch (scout.Mode)
            {
                case ScoutMode.Circling:
                    canvas.DrawArc(at, 4.5f * k, 0, Mathf.Tau, 16, color, 1.2f * k);
                    break;
                case ScoutMode.Wounded:
                    canvas.DrawLine(at - new Vector2(r, 0), at + new Vector2(r, 0), Colors.White, 1f * k);
                    canvas.DrawLine(at - new Vector2(0, r), at + new Vector2(0, r), Colors.White, 1f * k);
                    break;
                case ScoutMode.FoundReturning:
                    canvas.DrawColoredPolygon([at + new Vector2(0, -r - 3), at + new Vector2(r, -3), at + new Vector2(0, r - 3), at + new Vector2(-r, -3)], CaravanColor);
                    break;
                case ScoutMode.Watching:
                    canvas.DrawArc(at, 4f * k, 0, Mathf.Tau, 16, color, 1f * k);
                    canvas.DrawArc(at, 6.5f * k, 0, Mathf.Tau, 20, color with { A = 0.5f }, 1f * k);
                    if (detailed)
                    {
                        Font font = ThemeDB.FallbackFont;
                        string label = Tr("ui.track.mode.watching");
                        const int labelSize = 13;
                        Vector2 text = font.GetStringSize(label, HorizontalAlignment.Left, -1, labelSize);
                        Vector2 pos = at + new Vector2(-text.X / 2, (7f * k) + text.Y); // under the token: the place's name stands over it
                        canvas.DrawStringOutline(font, pos, label, HorizontalAlignment.Left, -1, labelSize, 4, Colors.Black with { A = 0.7f });
                        canvas.DrawString(font, pos, label, HorizontalAlignment.Left, -1, labelSize, color);
                    }

                    break;
                case ScoutMode.AwaitingBranch:
                    // Step 3b, wave 3б.14 (A2-07): he waits at a fork for the player's word — a ring and, on the big map, «?» over the token.
                    canvas.DrawArc(at, 4.5f * k, 0, Mathf.Tau, 16, color, 1.4f * k);
                    if (detailed)
                    {
                        Font font = ThemeDB.FallbackFont;
                        const int glyphSize = 16;
                        Vector2 text = font.GetStringSize("?", HorizontalAlignment.Left, -1, glyphSize);
                        Vector2 pos = at + new Vector2(-text.X / 2, -6f * k);
                        canvas.DrawStringOutline(font, pos, "?", HorizontalAlignment.Left, -1, glyphSize, 4, Colors.Black with { A = 0.7f });
                        canvas.DrawString(font, pos, "?", HorizontalAlignment.Left, -1, glyphSize, color);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    // Step 3b (A2-03): the places of the open investigations under the fog — on the big map a pale «?» for a place still left and a grey struck one
    // for a place a clue crossed out; on the minimap a small pale dot for a place left (the crossed ones are not worth its room).
    private void DrawSearch(CanvasItem canvas, MapLayout layout, int size, float k, bool detailed)
    {
        if (Simulation is not { } sim)
        {
            return;
        }

        Font font = ThemeDB.FallbackFont;
        const int glyphSize = 16;
        foreach (MinimapSearchMark mark in MinimapMarks.SearchMarks(sim))
        {
            Vector2 at = layout.ToLocal(TileCenter(mark.Tile % size, mark.Tile / size));
            if (!detailed)
            {
                if (mark.Alive)
                {
                    DrawMarker(canvas, at, 1f, _searchColor);
                }

                continue;
            }

            Color color = mark.Alive ? _searchColor : _searchStruck;
            Vector2 text = font.GetStringSize("?", HorizontalAlignment.Left, -1, glyphSize);
            Vector2 pos = at + new Vector2(-text.X / 2, text.Y / 3);
            canvas.DrawStringOutline(font, pos, "?", HorizontalAlignment.Left, -1, glyphSize, 4, Colors.Black with { A = 0.7f });
            canvas.DrawString(font, pos, "?", HorizontalAlignment.Left, -1, glyphSize, color);
            if (!mark.Alive)
            {
                float r = 2.5f * k;
                canvas.DrawLine(at + new Vector2(-r - 2, r), at + new Vector2(r + 2, -r - 2), Colors.Black with { A = 0.6f }, 2f);
                canvas.DrawLine(at + new Vector2(-r - 2, r), at + new Vector2(r + 2, -r - 2), _raidColor with { A = 0.75f }, 1.1f);
            }
        }
    }

    /// <summary>Step 3b: the colour of a scout's token on the track by what he does.</summary>
    public static Color ScoutColor(ScoutMode mode) => mode switch
    {
        ScoutMode.Circling => Ui.UiTheme.Warn,
        ScoutMode.Wounded => _raidColor,
        ScoutMode.FoundReturning => CaravanColor,
        ScoutMode.Returning => new Color(0.7f, 0.7f, 0.7f),
        ScoutMode.Watching => new Color(0.55f, 0.8f, 0.95f), // step 3b, wave 3б.13: a watch's token, a cold sky blue
        ScoutMode.AwaitingBranch => new Color(1f, 0.82f, 0.35f), // wave 3б.14: waiting at a fork, a candle's amber
        _ => _scoutColor,
    };

    // Step 3b: the scout's way and token (a hunter's green) and the trail's faint marks (dried earth).
    private static readonly Color _scoutColor = new(0.45f, 0.85f, 0.45f);
    private static readonly Color _trailColor = new(0.55f, 0.35f, 0.2f);

    // Step 3b wave 3б.3 (WLD-11): the worn war path of a camp (trodden earth, browner and stronger than the trail's faint marks).
    private static readonly Color _warPathColor = new(0.72f, 0.46f, 0.20f, 0.9f);

    // The camera frame of the minimap on a layer of its own: a camera move redraws only this rectangle, not the map under it.
    private sealed partial class CameraFrameLayer : Control
    {
        private readonly MinimapView _owner;

        internal CameraFrameLayer(MinimapView owner)
        {
            _owner = owner;
            Name = "CameraFrame";
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }

        public override void _Draw()
        {
            if (_owner.Simulation?.World is not null && _owner._texture is not null)
            {
                _owner.DrawCameraFrame(this, _owner.Layout(), 1f);
            }
        }
    }

    /// <summary>Colour of a settlement site's marker.</summary>
    public static Color SiteColor(Faction faction) => WorldNames.IsEvil(faction) ? new Color(0.85f, 0.2f, 0.2f) : new Color(0.3f, 0.6f, 1f);

    /// <summary>Colour of a point of interest's marker.</summary>
    public static Color PoiColor(PoiKind kind) => kind switch
    {
        PoiKind.Lair => new Color(0.9f, 0.35f, 0.2f),
        PoiKind.Ruins => new Color(0.85f, 0.85f, 0.85f),
        _ => new Color(0.95f, 0.78f, 0.25f),
    };

    /// <summary>Colour of the start marker.</summary>
    public static Color StartColor => _startColor;

    /// <summary>Colour of raid marks.</summary>
    public static Color RaidColor => _raidColor;

    /// <summary>Colour of the caravan's mark (M5 slice C2).</summary>
    public static Color CaravanColor { get; } = new(0.98f, 0.8f, 0.2f);

    /// <summary>The tile index of the caravan standing at the storage, or null (smoke tests read it).</summary>
    public static int? CaravanTile(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Core.Trade.CaravanRules.Standing(world) is { } caravan ? caravan.Tile : null;
    }

    /// <summary>Translation key of a settlement site's name on the big map.</summary>
    public static string SiteKey(Faction faction) => "ui.map.site." + WorldNames.ToName(faction);

    /// <summary>Translation key of a point of interest's name on the big map.</summary>
    public static string PoiKey(PoiKind kind) => "ui.map.poi." + WorldNames.ToName(kind);

    /// <summary>Translation key of the corner hint of the minimap ("click or M: big map").</summary>
    public const string ExpandHintKey = "ui.map.expand_hint";

    /// <summary>Translation key of the start's name on the big map.</summary>
    public const string StartKey = "ui.map.start";

    /// <summary>The fit-to-box layout of the map in a box of <paramref name="box"/> at <paramref name="zoom"/> around world point <paramref name="center"/> (null: the map's middle).</summary>
    public MapLayout LayoutFor(Rect2 box, float zoom, Vector2? center)
    {
        int size = Simulation?.World?.Size ?? 1;
        float worldWidth = IsoProjection.TileWidth * size;
        float worldHeight = IsoProjection.TileHeight * size;
        Vector2 avail = box.Size - new Vector2(2 * Padding, 2 * Padding);
        float scale = Math.Max(Math.Min(avail.X / worldWidth, avail.Y / worldHeight), 1e-6f) * zoom;
        (int minX, _, _, _) = IsoProjection.MapBounds(size);
        var worldMin = new Vector2(minX, 0);
        Vector2 middle = worldMin + (new Vector2(worldWidth, worldHeight) / 2);
        Vector2 origin = (box.GetCenter() - (((center ?? middle) - worldMin) * scale)).Round();
        return new MapLayout(scale, origin, worldMin);
    }

    private static void DrawMarker(CanvasItem canvas, Vector2 at, float radius, Color color)
    {
        canvas.DrawCircle(at, radius + 1f, Colors.Black);
        canvas.DrawCircle(at, radius, color);
    }

    /// <summary>The world box of the map in world pixels (the limit of the big map's pan).</summary>
    public Rect2 WorldBounds()
    {
        int size = Simulation?.World?.Size ?? 1;
        (int minX, _, _, _) = IsoProjection.MapBounds(size);
        return new Rect2(minX, 0, IsoProjection.TileWidth * size, IsoProjection.TileHeight * size);
    }

    /// <summary>Number of markers of <paramref name="layer"/> the big map shows now (explored and not filtered out).</summary>
    public int VisibleMarkerCount(MapLayer layer)
    {
        int count = 0;
        foreach (MapMarker marker in CollectMarkers(Layout(), detailed: true))
        {
            if (marker.Layer == layer)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// The explored place nearest to tile (<paramref name="x"/>, <paramref name="y"/>) within <paramref name="radius"/> tiles (the start, a
    /// settlement site, a chest, ruins or a place of power that has a marker), or null: the card of a place on the big map (iteration 2, В11).
    /// </summary>
    public MapPlace? PlaceNear(int x, int y, int radius)
    {
        if (Simulation is not { World: { } world } sim)
        {
            return null;
        }

        MapPlace? best = null;
        long bestDistance = ((long)radius * radius) + 1;

        void Consider(MapLayer layer, int px, int py, string labelKey, string? knownKey = null)
        {
            long dx = px - x;
            long dy = py - y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = new MapPlace(layer, px, py, labelKey, knownKey);
            }
        }

        WorldMap map = world.Map;
        (int X, int Y) start = Construction.CenterTile(sim) ?? (map.Start.X, map.Start.Y);
        Consider(MapLayer.Start, start.X, start.Y, StartKey);
        foreach (SettlementSite site in map.SettlementSites)
        {
            if (!WorldNames.IsEvil(site.Faction) && world.Fog.IsExplored(site.X, site.Y))
            {
                Consider(MapLayer.HumanSites, site.X, site.Y, SiteKey(site.Faction));
            }
        }

        // Step 3b (WLD-05): camps by the faction table, empty sites as abandoned camps; A2-03: the places of the search under the fog.
        foreach (int camp in MinimapMarks.CampsSeen(sim))
        {
            Consider(MapLayer.OrcSites, camp % world.Size, camp / world.Size, SiteKey(Faction.Orc));
        }

        foreach (int site in MinimapMarks.AbandonedSeen(sim))
        {
            Consider(MapLayer.AbandonedSites, site % world.Size, site / world.Size, AbandonedKey);
        }

        foreach (MinimapStand stand in MinimapMarks.StandsSeen(sim))
        {
            Consider(MapLayer.Stands, stand.Tile % world.Size, stand.Tile / world.Size, stand.Ashes ? MinimapMarks.StandAshesKey : MinimapMarks.StandKey);
        }

        foreach (MinimapSearchMark mark in MinimapMarks.SearchMarks(sim))
        {
            Consider(MapLayer.Raids, mark.Tile % world.Size, mark.Tile / world.Size, SearchKey, mark.Excluded is { } kind ? MinimapMarks.ExcludedKey(kind) : SearchAliveKey);
        }

        for (int i = 0; i < map.PointsOfInterest.Count; i++)
        {
            PointOfInterest poi = map.PointsOfInterest[i];
            if (!ShowsPoiMarker(world, i))
            {
                continue;
            }

            MapLayer layer = poi.Kind switch { PoiKind.Lair => MapLayer.Lairs, PoiKind.Ruins => MapLayer.Ruins, _ => MapLayer.Chests };
            Consider(layer, poi.X, poi.Y, poi.Kind == PoiKind.Lair && Core.Loot.LairSites.IsLair(sim, i) ? Game.Ui.LairText.MapLabel(this, sim, i) : PoiKey(poi.Kind));
        }

        return best;
    }

    // Explored markers of the layers that are on (the minimap shows all of them), most important first.
    private List<MapMarker> CollectMarkers(MapLayout layout, bool detailed)
    {
        var list = new List<MapMarker>();
        GameWorld? world = Simulation?.World;
        if (world is null)
        {
            return list;
        }

        FogOfWar fog = world.Fog;
        WorldMap map = world.Map;
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.Start))
        {
            // The settlement marker stands at the center (campfire, then town hall); at the start point while there is none.
            (int X, int Y) settlement = Construction.CenterTile(Simulation!) ?? (map.Start.X, map.Start.Y);
            list.Add(new MapMarker(MapLayer.Start, layout.ToLocal(TileCenter(settlement.X, settlement.Y)), 3.5f, _startColor, StartKey, true));
        }

        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.HumanSites))
        {
            foreach (SettlementSite site in map.SettlementSites)
            {
                if (!WorldNames.IsEvil(site.Faction) && fog.IsExplored(site.X, site.Y))
                {
                    list.Add(new MapMarker(MapLayer.HumanSites, layout.ToLocal(TileCenter(site.X, site.Y)), 2.5f, SiteColor(site.Faction), SiteKey(site.Faction), true));
                }
            }
        }

        // Step 3b (WLD-05): an orc camp is marked where a camp of the faction table stands, never on an empty site of the generator.
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.OrcSites))
        {
            foreach (int camp in MinimapMarks.CampsSeen(Simulation!))
            {
                list.Add(new MapMarker(MapLayer.OrcSites, layout.ToLocal(TileCenter(camp % world.Size, camp / world.Size)), 2.5f, SiteColor(Faction.Orc),
                    SiteKey(Faction.Orc), true));
            }
        }

        // Step 3b, wave 3б.10 (A2-17): a raid's stand is a tent with the clan's shield, never a camp's dot; left or burnt, the same tent in ash.
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.Stands))
        {
            foreach (MinimapStand stand in MinimapMarks.StandsSeen(Simulation!))
            {
                Vector2 at = layout.ToLocal(TileCenter(stand.Tile % world.Size, stand.Tile / world.Size));
                list.Add(stand.Ashes
                    ? new MapMarker(MapLayer.Stands, at, 2f, StandAshesColor, MinimapMarks.StandAshesKey, false, MarkShape.Ashes)
                    : new MapMarker(MapLayer.Stands, at, 2.5f, StandColor, MinimapMarks.StandKey, true, MarkShape.Tent, ClanCrest.Of(Simulation!.Seed, stand.Camp)));
            }
        }

        // Step 3b (WLD-05): an explored empty site of the orcs is an abandoned camp, a grey mark.
        if (!detailed || UserSettings.IsMapLayerShown(MapLayer.AbandonedSites))
        {
            foreach (int site in MinimapMarks.AbandonedSeen(Simulation!))
            {
                list.Add(new MapMarker(MapLayer.AbandonedSites, layout.ToLocal(TileCenter(site % world.Size, site / world.Size)), 2f, AbandonedColor,
                    AbandonedKey, false));
            }
        }

        foreach ((PoiKind kind, MapLayer layer, bool major) in new[] { (PoiKind.Lair, MapLayer.Lairs, true), (PoiKind.Ruins, MapLayer.Ruins, false), (PoiKind.Chest, MapLayer.Chests, false) })
        {
            if (detailed && !UserSettings.IsMapLayerShown(layer))
            {
                continue;
            }

            for (int i = 0; i < map.PointsOfInterest.Count; i++)
            {
                PointOfInterest poi = map.PointsOfInterest[i];
                if (poi.Kind != kind || !ShowsPoiMarker(world, i))
                {
                    continue;
                }

                // Wave 4: a place of power after scouting names its kind and guard; a taken one shows the player's colour.
                if (kind == PoiKind.Lair && Core.Loot.LairSites.IsLair(Simulation!, i))
                {
                    bool taken = world.Pois.IsOpened(i);
                    Color color = taken ? _heldColor : PoiColor(kind);
                    list.Add(new MapMarker(layer, layout.ToLocal(TileCenter(poi.X, poi.Y)), taken ? 2.8f : 2.4f, color, Game.Ui.LairText.MapLabel(this, Simulation!, i), major));
                    continue;
                }

                list.Add(new MapMarker(layer, layout.ToLocal(TileCenter(poi.X, poi.Y)), 2f, PoiColor(kind), PoiKey(kind), major));
            }
        }

        return list;
    }

    /// <summary>
    /// True when point of interest <paramref name="index"/> has a marker on the minimap and the world map: it is explored, and a chest or
    /// ruins is not opened yet (iteration 2 И3: an opened one is a plundered decoration, not a goal; a place of power keeps its marker).
    /// </summary>
    public static bool ShowsPoiMarker(GameWorld world, int index)
    {
        ArgumentNullException.ThrowIfNull(world);
        PointOfInterest poi = world.Map.PointsOfInterest[index];
        return world.Fog.IsExplored(poi.X, poi.Y) && (poi.Kind is not (PoiKind.Chest or PoiKind.Ruins) || !world.Pois.IsOpened(index));
    }

    // Step 4 wave 4.1 (P-324): the screen box a tent mark (a camp, a stand, its ashes) takes with the clan's shield over a stand standing; null
    // for a dot. Names keep off it (DrawName).
    private static Rect2? IconRect(MapMarker marker, float k, bool detailed)
    {
        float r = (marker.Radius * k) + 2f;
        if (marker.Shape == MarkShape.Dot)
        {
            // Step 4 wave 4.8 (VIS-15): the family's banner over the own town takes its box too (13 px, centre radius + 9 px above).
            return detailed && marker.Layer == MapLayer.Start && FamilyArmsStore.Current is not null
                ? new Rect2(marker.At.X - 7f, marker.At.Y - (marker.Radius * k) - 9f - 7f, 14f, (marker.Radius * k) + 9f + 7f + r)
                : null;
        }

        // The shield: 11 px a side, its centre radius + 9 px above the mark (DrawMapOn).
        float top = detailed && marker.Arms is not null && marker.Shape == MarkShape.Tent ? (marker.Radius * k) + 9f + 7f : r;
        return new Rect2(marker.At.X - r, marker.At.Y - top, 2f * r, top + r);
    }

    // Draws a name above a marker (else below it, MinimapMarks.NamePlace) unless it would overlap a name already placed or another mark;
    // returns whether it was drawn.
    private static bool DrawName(CanvasItem canvas, Font font, Vector2 at, float radius, string text, List<Rect2> placed, IEnumerable<Rect2> icons)
    {
        const int FontSize = 15;
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
        (float X, float Y, float W, float H)[] blocking = [.. placed.Concat(icons).Select(r => (r.Position.X, r.Position.Y, r.Size.X, r.Size.Y))];
        if (MinimapMarks.NamePlace(at.X, at.Y, radius, size.X, size.Y, blocking) is not { } place)
        {
            return false;
        }

        var box = new Rect2(place.Box.X, place.Box.Y, place.Box.W, place.Box.H);
        Vector2 pos = new(place.TextX, place.TextY);
        placed.Add(box);

        // Iteration 2 (В11): the name stands on a parchment plate with an edge, so it reads over any ground and the fog. The map is
        // paper (ADR 0041): the plate is «Пергамент»'s paper and ink.
        Rect2 plate = box.Grow(2f);
        canvas.DrawRect(plate, Ui.Kit.Tok.PaperSheet with { A = 0.92f });
        canvas.DrawRect(plate, Ui.Kit.Tok.PaperLine, filled: false, width: 1f);
        canvas.DrawString(font, pos, text, HorizontalAlignment.Left, -1, FontSize, Ui.Kit.Tok.PaperInk);
        return true;
    }

    // Wave 4: a place of power the player has taken (its banner's blue).
    private static readonly Color _heldColor = new(0.35f, 0.6f, 1f);

    /// <summary>
    /// A place of the big map: its layer, its tile and the translation key (or text) of its name; <paramref name="KnownKey"/> what the player knows
    /// of it (null: the layer's line; step 3b, a place of the search says whether it is left or why it was crossed out).
    /// </summary>
    public readonly record struct MapPlace(MapLayer Layer, int X, int Y, string LabelKey, string? KnownKey = null);

    /// <summary>Step 3b (WLD-05): the colour of an abandoned camp's mark (ash grey).</summary>
    public static Color AbandonedColor { get; } = new(0.62f, 0.6f, 0.56f);

    /// <summary>Step 3b (WLD-05): translation key of an abandoned camp's name on the big map.</summary>
    public const string AbandonedKey = MinimapMarks.AbandonedKey;

    /// <summary>Step 3b (A2-03): translation key of the name of a place of the search.</summary>
    public const string SearchKey = MinimapMarks.SearchKey;

    /// <summary>Step 3b (A2-03): translation key of what is known of a place of the search still left.</summary>
    public const string SearchAliveKey = MinimapMarks.SearchAliveKey;

    // Step 3b (A2-03): the «?» of a place of the search (a pale parchment) and the strike over one crossed out.
    private static readonly Color _searchColor = new(0.93f, 0.88f, 0.74f, 0.85f);
    private static readonly Color _searchStruck = new(0.74f, 0.71f, 0.66f, 0.8f);

    /// <summary>Step 3b, wave 3б.10 (A2-17): the colour of a standing raid stand's mark (amber: not the camp's red).</summary>
    public static Color StandColor { get; } = new(0.97f, 0.62f, 0.16f);

    /// <summary>Step 3b, wave 3б.10 (A2-17): the colour of the mark of a stand's ashes (dark ash).</summary>
    public static Color StandAshesColor { get; } = new(0.5f, 0.47f, 0.43f);

    // What a mark is drawn as: a dot (the places), a tent (a raid stand standing), a hollow tent with a cross (a stand's ashes).
    private enum MarkShape
    {
        Dot,
        Tent,
        Ashes,
    }

    private readonly record struct MapMarker(MapLayer Layer, Vector2 At, float Radius, Color Color, string LabelKey, bool Major, MarkShape Shape = MarkShape.Dot,
        ClanHeraldry? Arms = null);

    // A tent: a triangle with a dark outline, a dark doorway; ashes: the outline only, a cross over it.
    private static void DrawTent(CanvasItem canvas, Vector2 at, float radius, Color color, bool ashes)
    {
        float r = radius + 1.5f;
        Vector2[] outer = [at + new Vector2(0, -r - 1.5f), at + new Vector2(r + 1.5f, r * 0.8f), at + new Vector2(-r - 1.5f, r * 0.8f)];
        canvas.DrawColoredPolygon(outer, Colors.Black);
        Vector2[] inner = [at + new Vector2(0, -r), at + new Vector2(r, r * 0.7f), at + new Vector2(-r, r * 0.7f)];
        if (!ashes)
        {
            canvas.DrawColoredPolygon(inner, color);
            canvas.DrawLine(at + new Vector2(0, -r * 0.1f), at + new Vector2(0, r * 0.7f), Colors.Black, 1f);
            return;
        }

        canvas.DrawColoredPolygon(inner, color with { A = 0.55f });
        canvas.DrawLine(at + new Vector2(-r * 0.7f, -r * 0.3f), at + new Vector2(r * 0.7f, r * 0.7f), Colors.Black, 1.5f);
        canvas.DrawLine(at + new Vector2(r * 0.7f, -r * 0.3f), at + new Vector2(-r * 0.7f, r * 0.7f), Colors.Black, 1.5f);
    }

    private static Vector2 TileCenter(int x, int y)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        return new Vector2(px, py);
    }

    private static Color BaseColor(Biome biome, TileFeatures features, int height)
    {
        Color c = WorldArt.GroundKindOf(biome, features) switch
        {
            1 => _forest,
            2 => _mountain,
            3 => _wasteland,
            4 => _water,
            5 => _river,
            _ => _meadow,
        };

        // Higher ground is a little lighter, so relief reads on the minimap.
        float shade = (features & (TileFeatures.Water | TileFeatures.River)) != 0 ? 1f : 0.86f + (0.07f * height);
        return new Color(Math.Min(c.R * shade, 1f), Math.Min(c.G * shade, 1f), Math.Min(c.B * shade, 1f));
    }

    private void BindSimulation(Simulation simulation)
    {
        Simulation = simulation;
        _image = null;
        _texture = null;
        UploadCount = 0;
        GameWorld? world = simulation.World;
        if (world is null)
        {
            QueueRedraw();
            _frameLayer?.QueueRedraw();
            return;
        }

        int size = world.Size;
        TerrainMap terrain = world.Map.Terrain;
        ReadOnlySpan<byte> heights = terrain.Heights;
        ReadOnlySpan<Biome> biomes = terrain.Biomes;
        ReadOnlySpan<TileFeatures> features = terrain.Features;
        _baseColors = new byte[size * size * 3];
        _pixels = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            Color c = BaseColor(biomes[i], features[i], heights[i]);
            _baseColors[i * 3] = (byte)c.R8;
            _baseColors[(i * 3) + 1] = (byte)c.G8;
            _baseColors[(i * 3) + 2] = (byte)c.B8;
        }

        _drawnVersions = new long[world.Fog.ChunksPerSide * world.Fog.ChunksPerSide];
        Array.Fill(_drawnVersions, -1);
        Refresh();
        QueueRedraw();
        _frameLayer?.QueueRedraw();
    }

    private void WritePixel(int tile, FogState state)
    {
        int p = tile * 4;
        int c = tile * 3;
        float factor = state switch
        {
            FogState.Visible => 1f,
            FogState.Explored => ExploredFactor,
            _ => 0f,
        };
        _pixels[p] = (byte)(_baseColors[c] * factor);
        _pixels[p + 1] = (byte)(_baseColors[c + 1] * factor);
        _pixels[p + 2] = (byte)(_baseColors[c + 2] * factor);
        _pixels[p + 3] = 255;
    }

    // Scale (minimap px per world px), top-left of the diamond's box in the control, world top-left of the map box.
    private MapLayout Layout() => LayoutFor(new Rect2(Vector2.Zero, Size), 1f, null);

    private WorldCamera? ResolveCamera() => _camera ?? GetViewport()?.GetCamera2D() as WorldCamera;
}
