using Core.Buildings;
using Core.DevConsole;
using Core.Fog;
using Core.Geometry;
using Core.Sim;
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
    /// The panes of the hub «Мир и войско» that live outside the window (UI v2 wave 5): the window adopts them while open and gives them
    /// back to <see cref="WorldHubParts.Parking"/> when it closes. Null: the window shows the map and the dossier only.
    /// </summary>
    public WorldHubParts? Parts { get; set; }

    /// <summary>The tab the hub opens on (<see cref="MapWindow.MapTab"/>, <see cref="MapWindow.FactionsTab"/>, <see cref="MapWindow.ArmyTab"/>).</summary>
    public int HubTab { get; set; }

    /// <summary>Raised when the hub's tab changed (the router follows it).</summary>
    public event Action<int>? HubTabChanged;

    /// <summary>Opens the hub (when closed) on <paramref name="tab"/>.</summary>
    public void OpenHub(int tab)
    {
        HubTab = tab;
        if (_window is null)
        {
            ToggleExpanded();
        }
        else
        {
            _window.ShowTab(tab);
        }
    }

    /// <summary>The window tells its tab changed.</summary>
    internal void TellTab(int tab)
    {
        HubTab = tab;
        HubTabChanged?.Invoke(tab);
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
            DrawMarker(canvas, markers[i].At, markers[i].Radius * k, markers[i].Color);
        }

        // Names go in priority order and are skipped where they would cover a name already placed; the minor categories get
        // names only when zoomed in. Text size never follows the zoom.
        LabelsDrawn = 0;
        if (detailed)
        {
            var placed = new List<Rect2>();
            foreach (MapMarker marker in markers)
            {
                if ((marker.Major || zoom >= MinorLabelZoom) && DrawName(canvas, font, marker.At, canvas.Tr(marker.LabelKey), placed))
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

        // Q19 (UX-27): the problems of the town, the player's fighters, the enemies it sees and the hero on top.
        DrawFighterMarks(canvas, layout, size, k, detailed);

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
            return;
        }

        long stretch = sim.Tick / MarkStretchTicks;
        if (stretch != _marksStretch || !ReferenceEquals(sim, _marksOf))
        {
            _marksStretch = stretch;
            _marksOf = sim;
            MinimapMarks.Collect(sim, _marks);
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

        void Consider(MapLayer layer, int px, int py, string labelKey)
        {
            long dx = px - x;
            long dy = py - y;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = new MapPlace(layer, px, py, labelKey);
            }
        }

        WorldMap map = world.Map;
        (int X, int Y) start = Construction.CenterTile(sim) ?? (map.Start.X, map.Start.Y);
        Consider(MapLayer.Start, start.X, start.Y, StartKey);
        foreach (SettlementSite site in map.SettlementSites)
        {
            if (world.Fog.IsExplored(site.X, site.Y))
            {
                Consider(WorldNames.IsEvil(site.Faction) ? MapLayer.OrcSites : MapLayer.HumanSites, site.X, site.Y, SiteKey(site.Faction));
            }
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

        foreach (MapLayer layer in new[] { MapLayer.HumanSites, MapLayer.OrcSites })
        {
            if (detailed && !UserSettings.IsMapLayerShown(layer))
            {
                continue;
            }

            foreach (SettlementSite site in map.SettlementSites)
            {
                if ((WorldNames.IsEvil(site.Faction) ? MapLayer.OrcSites : MapLayer.HumanSites) == layer && fog.IsExplored(site.X, site.Y))
                {
                    list.Add(new MapMarker(layer, layout.ToLocal(TileCenter(site.X, site.Y)), 2.5f, SiteColor(site.Faction), SiteKey(site.Faction), true));
                }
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

                // Wave 4: a place of power after scouting names its kind and guard; a held one shows the player's colour, one with
                // a band on it the threat's.
                if (kind == PoiKind.Lair && Core.Loot.LairSites.IsLair(Simulation!, i))
                {
                    bool taken = world.Pois.IsOpened(i);
                    bool occupied = taken && Core.Loot.LairSites.OccupantsOf(Simulation!, i).Count > 0;
                    Color color = occupied ? _occupiedColor : taken ? _heldColor : PoiColor(kind);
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

    // Draws a name above a marker unless it would overlap one already placed; returns whether it was drawn.
    private static bool DrawName(CanvasItem canvas, Font font, Vector2 at, string text, List<Rect2> placed)
    {
        const int FontSize = 15;
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
        Vector2 pos = at + new Vector2(-size.X / 2, -9);
        var box = new Rect2(pos.X, pos.Y - size.Y + 4, size.X, size.Y).Grow(2f);
        foreach (Rect2 other in placed)
        {
            if (other.Intersects(box))
            {
                return false;
            }
        }

        placed.Add(box);

        // Iteration 2 (В11): the name stands on a parchment plate with a brass edge, so it reads over any ground and the fog.
        Rect2 plate = box.Grow(2f);
        canvas.DrawRect(plate, Ui.Kit.Tok.SurfacePaper with { A = 0.92f });
        canvas.DrawRect(plate, Ui.Kit.Tok.LineHair, filled: false, width: 1f);
        canvas.DrawString(font, pos, text, HorizontalAlignment.Left, -1, FontSize, Ui.Kit.Tok.TextPaper);
        return true;
    }

    // Wave 4: a place of power the player holds (its banner's blue) and one a band of the orcs stands on (red).
    private static readonly Color _heldColor = new(0.35f, 0.6f, 1f);
    private static readonly Color _occupiedColor = new(1f, 0.15f, 0.15f);

    /// <summary>A place of the big map: its layer, its tile and the translation key (or text) of its name.</summary>
    public readonly record struct MapPlace(MapLayer Layer, int X, int Y, string LabelKey);

    private readonly record struct MapMarker(MapLayer Layer, Vector2 At, float Radius, Color Color, string LabelKey, bool Major);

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
