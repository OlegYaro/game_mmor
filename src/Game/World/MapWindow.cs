using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.Ui;
using Godot;

namespace Game.World;

/// <summary>Where the map is drawn: minimap pixels per world pixel, the local point of <see cref="WorldMin"/>, the world top-left of the map box.</summary>
/// <param name="Scale">Local pixels per world pixel.</param>
/// <param name="Origin">Local point where <paramref name="WorldMin"/> lands.</param>
/// <param name="WorldMin">World top-left of the map's bounding box.</param>
public readonly record struct MapLayout(float Scale, Vector2 Origin, Vector2 WorldMin)
{
    /// <summary>Local point of a world point.</summary>
    public Vector2 ToLocal(Vector2 world) => ((world - WorldMin) * Scale) + Origin;

    /// <summary>World point of a local point.</summary>
    public Vector2 ToWorld(Vector2 local) => ((local - Origin) / Scale) + WorldMin;
}

/// <summary>
/// The big map (FR-UI-01, MVP "map": opened by a click on the minimap or the key M; the world map mode
/// <see cref="Gameplay.InputMode.WorldMap"/>, FR-UI-11): a modal layer over the whole screen that dims the game and shows the
/// map in a panel of about 85% of the screen, with the names of the explored settlements, chests, ruins and lairs, a legend of
/// the markers and the key hints. The wheel (high-resolution wheels by their part steps), a pinch and a Ctrl or Cmd two-finger
/// scroll zoom around the pointer, a drag or a two-finger scroll pans (ADR 0031); a click on the map picks a travel target
/// (M5 slice C5): the travel panel on the right shows the time or why not, the companions and "В путь"; "Камера сюда" centres
/// the camera there and closes the map, as a click did before. Esc, M, the close cross or a click on the dimmed rest close it.
/// It draws through <see cref="MinimapView.DrawMapOn"/>, so it shows exactly what the minimap knows (fog, raids, the camera).
/// </summary>
public partial class MapWindow : Control
{
    /// <summary>Share of the screen the panel takes.</summary>
    public const float ScreenShare = 0.85f;

    private MinimapView _minimap = null!;
    private MapViewState _view = null!;
    private PanelContainer _panel = null!;
    private MapCanvas _canvas = null!;
    private readonly Dictionary<MapLayer, CheckBox> _layerBoxes = [];
    private TravelPanel _travel = null!;
    private TargetCard _card = null!;
    private HordeStrip _horde = null!;

    /// <summary>The strip of the Great Horde (wave 4b-4): its stage, readiness and the camps that join.</summary>
    public HordeStrip Horde => _horde;

    /// <summary>How near (local pixels) a click must fall to a settlement's marker to pick it as a target (iteration 2, Б9).</summary>
    public const float MarkerPickPixels = 14f;

    /// <summary>Creates an unbound window (the engine needs a parameterless constructor).</summary>
    public MapWindow()
    {
    }

    /// <summary>Creates the window for <paramref name="minimap"/> (added as its child).</summary>
    public MapWindow(MinimapView minimap)
    {
        _minimap = minimap;
        _view = new MapViewState(minimap);
    }

    /// <summary>Zoom factor over the fit-to-panel scale (1 to 12).</summary>
    public float Zoom => _view.Zoom;

    /// <summary>World point at the middle of the map area, or null for the map's middle.</summary>
    public Vector2? Center => _view.Center;

    /// <summary>The check box of a map layer in the filter panel.</summary>
    public CheckBox LayerBox(MapLayer layer) => _layerBoxes[layer];

    /// <summary>The rectangle of the map area in viewport pixels.</summary>
    public Rect2 MapRect => _canvas.GetGlobalRect();

    /// <summary>The travel panel (M5 slice C5).</summary>
    public TravelPanel Travel => _travel;

    /// <summary>The card of the target (iteration 2, Б9): shown for a camp picked on its marker.</summary>
    public TargetCard Card => _card;

    /// <summary>Shows the card of settlement <paramref name="settlement"/> in place of the travel panel (0: the travel panel again).</summary>
    public void ShowSettlement(int settlement)
    {
        _card.Show(settlement);
        _travel.Visible = !_card.Visible;
        Redraw();
    }

    /// <summary>The simulation the map shows, or null.</summary>
    public Simulation? Simulation => _minimap.Simulation;

    /// <summary>Queues a player command through the minimap's sender.</summary>
    public void Send(ISimCommand command) => _minimap.Send?.Invoke(command);

    /// <summary>Closes the map.</summary>
    public void Close()
    {
        if (_minimap.IsExpanded)
        {
            _minimap.ToggleExpanded();
        }
    }

    public override void _Ready()
    {
        TopLevel = true;
        MouseFilter = MouseFilterEnum.Stop;
        // Full-rect anchors already cover the viewport (a top-level control): setting Size here only drew Godot's
        // "non-equal opposite anchors" warning.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 50;

        float margin = (1f - ScreenShare) / 2f;
        _panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        _panel.AnchorLeft = margin;
        _panel.AnchorTop = margin;
        _panel.AnchorRight = 1f - margin;
        _panel.AnchorBottom = 1f - margin;
        AddChild(_panel);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _panel.AddChild(column);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        head.AddChild(UiTheme.Label("ui.map.title", UiTheme.Title));
        Label hint = UiTheme.Label("ui.map.hint2", UiTheme.Muted);
        hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(hint);
        head.AddChild(ZoomButton("−", "ui.map.zoom_out", () => ZoomCentered(-1)));
        head.AddChild(ZoomButton("+", "ui.map.zoom_in", () => ZoomCentered(1)));
        head.AddChild(ZoomButton("⌂", "ui.map.zoom_reset", ResetView));
        var close = new Button { Text = "×", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.window.close", CustomMinimumSize = new Vector2(40, 36) };
        close.Pressed += _minimap.ToggleExpanded;
        head.AddChild(close);
        column.AddChild(head);

        // Wave 4b-4 (Г7): the declared Great Horde's strip, over the map while the Horde gathers or marches.
        _horde = new HordeStrip { Source = () => Simulation };
        column.AddChild(_horde);

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _canvas = new MapCanvas { Window = this, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true, MouseFilter = MouseFilterEnum.Stop };
        body.AddChild(_canvas);
        // Iteration 2 (Б9): the card of a camp picked on its marker stands over the travel panel; one of the two shows.
        var side = new VBoxContainer { Name = "Side", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddChild(side);
        _card = new TargetCard { Window = this, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        side.AddChild(_card);
        _travel = new TravelPanel { Window = this, Name = "TravelPanel", SizeFlagsVertical = SizeFlags.ExpandFill };
        side.AddChild(_travel);
        column.AddChild(body);
        column.AddChild(Legend());
        Sync();
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.62f));

    public override void _GuiInput(InputEvent @event)
    {
        // A click on the dimmed rest closes the map.
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
        {
            AcceptEvent();
            _minimap.ToggleExpanded();
        }
    }

    // Esc and M close before anything else sees them (the pause menu must not open under the map).
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        if (!key.Echo && (key.Keycode == Key.Escape || key.PhysicalKeycode == Key.M))
        {
            GetViewport().SetInputAsHandled();
            _minimap.ToggleExpanded();
        }
        else if (key.PhysicalKeycode is Key.Equal or Key.KpAdd)
        {
            // Physical keys (ADR 0031), as the world camera reads them: the Russian layout works the same.
            GetViewport().SetInputAsHandled();
            ZoomCentered(1);
        }
        else if (key.PhysicalKeycode is Key.Minus or Key.KpSubtract)
        {
            GetViewport().SetInputAsHandled();
            ZoomCentered(-1);
        }
        else if (!key.Echo && key.PhysicalKeycode is Key.Key0 or Key.Kp0)
        {
            GetViewport().SetInputAsHandled();
            ResetView();
        }
    }

    /// <summary>Asks the map area to draw again.</summary>
    public void Redraw() => _canvas?.QueueRedraw();

    /// <summary>Zooms by <paramref name="steps"/> wheel steps (negative: out) keeping the world point under <paramref name="local"/> in place.</summary>
    public void ZoomAt(Vector2 local, int steps)
    {
        Sync();
        _view.ZoomAt(local, steps);
        Redraw();
    }

    /// <summary>Multiplies the zoom by <paramref name="factor"/> (a pinch, a part wheel step) keeping the world point under <paramref name="local"/> in place.</summary>
    public void ZoomBy(Vector2 local, float factor)
    {
        Sync();
        _view.ZoomBy(local, factor);
        Redraw();
    }

    /// <summary>
    /// A two-finger trackpad scroll over the map (ADR 0031): it moves the map, or zooms it with Ctrl or Cmd (the setting
    /// «Трекпад: прокрутка — зум» swaps the two).
    /// </summary>
    public void Scroll(Vector2 local, Vector2 delta, bool modifier)
    {
        CameraFile settings = WorldCamera.Settings;
        if (UserSettings.TrackpadScrollZooms != modifier)
        {
            ZoomBy(local, MathF.Exp(-delta.Y * settings.PanZoomPerUnit));
            return;
        }

        PanBy(-delta * settings.PanGesturePixels);
    }

    /// <summary>Zooms around the middle of the map area.</summary>
    public void ZoomCentered(int steps) => ZoomAt(_canvas.Size / 2, steps);

    /// <summary>Shows the whole map again.</summary>
    public void ResetView()
    {
        _view.Reset();
        Redraw();
    }

    /// <summary>Moves the view by <paramref name="delta"/> local pixels.</summary>
    public void PanBy(Vector2 delta)
    {
        Sync();
        _view.PanBy(delta);
        Redraw();
    }

    /// <summary>The layout the map area draws with now.</summary>
    public MapLayout CurrentLayout()
    {
        Sync();
        return _view.Layout;
    }

    private void Sync() => _view.ViewSize = _canvas.Size;

    private static Button ZoomButton(string text, string tip, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, TooltipText = tip, CustomMinimumSize = new Vector2(40, 36) };
        button.Pressed += pressed;
        return button;
    }

    /// <summary>
    /// A click on the map (M5 slice C5): on the marker of an explored camp its target card shows (iteration 2, Б9); elsewhere a tile of the
    /// map becomes the travel target of the panel; outside the map the camera goes there and the map closes, as before.
    /// </summary>
    public void ClickAt(Vector2 local)
    {
        MapLayout layout = CurrentLayout();
        Vector2 world = layout.ToWorld(local);
        (int x, int y) = IsoProjection.TileAtPixel(Mathf.FloorToInt(world.X), Mathf.FloorToInt(world.Y));
        if (Simulation is { World: { } map } sim && x >= 0 && y >= 0 && x < map.Size && y < map.Size)
        {
            int radius = Math.Max(1, Mathf.CeilToInt(MarkerPickPixels / Math.Max(0.001f, layout.Scale * IsoProjection.HalfWidth)));
            if (Battle.CampaignTargets.SettlementNear(sim, x, y, radius) is var settlement and not 0)
            {
                ShowSettlement(settlement);
                return;
            }

            ShowSettlement(0);
            PickTarget(x, y);
            return;
        }

        _minimap.CenterCamera(world);
        _minimap.ToggleExpanded();
    }

    /// <summary>Picks tile (<paramref name="x"/>, <paramref name="y"/>) as the travel target (the panel shows the time or why not).</summary>
    public void PickTarget(int x, int y)
    {
        _travel.Pick(x, y);
        Redraw();
    }

    /// <summary>"Камера сюда": the camera goes to the travel target and the map closes.</summary>
    public void CenterCameraOnTarget()
    {
        if (!_travel.HasTarget)
        {
            return;
        }

        (int px, int py) = IsoProjection.TileCenter(_travel.Target.X, _travel.Target.Y);
        _minimap.CenterCamera(new Vector2(px, py));
        _minimap.ToggleExpanded();
    }

    /// <summary>Draws the map into the area (called from the area's draw), then the travel target's ring.</summary>
    internal void DrawInto(CanvasItem canvas)
    {
        MapLayout layout = CurrentLayout();
        _minimap.DrawMapOn(canvas, layout, detailed: true, _view.Zoom);
        if (_travel is { HasTarget: true } travel)
        {
            (int px, int py) = IsoProjection.TileCenter(travel.Target.X, travel.Target.Y);
            Vector2 at = layout.ToLocal(new Vector2(px, py));
            Color color = travel.Plan.CanStart ? new Color(1f, 0.85f, 0.3f) : new Color(0.9f, 0.35f, 0.3f);
            canvas.DrawArc(at, 9f, 0f, Mathf.Tau, 24, color, 2.5f);
            canvas.DrawLine(at + new Vector2(-4, 0), at + new Vector2(4, 0), color, 2f);
            canvas.DrawLine(at + new Vector2(0, -4), at + new Vector2(0, 4), color, 2f);
        }
    }

    // The legend doubles as the layer filter: one check box per category with its colour dot; unchecked hides icon and name.
    private HFlowContainer Legend()
    {
        var row = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("h_separation", UiTheme.SpaceL);
        AddLegend(row, MapLayer.Start, MinimapView.StartColor, MinimapView.StartKey);
        AddLegend(row, MapLayer.HumanSites, MinimapView.SiteColor(Faction.Human), MinimapView.SiteKey(Faction.Human));
        AddLegend(row, MapLayer.OrcSites, MinimapView.SiteColor(Faction.Orc), MinimapView.SiteKey(Faction.Orc));
        AddLegend(row, MapLayer.Chests, MinimapView.PoiColor(PoiKind.Chest), MinimapView.PoiKey(PoiKind.Chest));
        AddLegend(row, MapLayer.Ruins, MinimapView.PoiColor(PoiKind.Ruins), MinimapView.PoiKey(PoiKind.Ruins));
        AddLegend(row, MapLayer.Lairs, MinimapView.PoiColor(PoiKind.Lair), MinimapView.PoiKey(PoiKind.Lair));
        AddLegend(row, MapLayer.Raids, MinimapView.RaidColor, "ui.map.legend.raid");
        var frame = new Panel { CustomMinimumSize = new Vector2(18, 12), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        frame.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0, 0, 0, 0), Colors.White, 1, 0, 0, 0));
        var view = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        view.AddThemeConstantOverride("separation", 6);
        view.AddChild(frame);
        view.AddChild(UiTheme.Label("ui.map.legend.view", UiTheme.Muted));
        row.AddChild(view);
        return row;
    }

    private void AddLegend(HFlowContainer row, MapLayer layer, Color color, string key)
    {
        var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        item.AddThemeConstantOverride("separation", 4);
        var box = new CheckBox { Text = key, ButtonPressed = UserSettings.IsMapLayerShown(layer), FocusMode = FocusModeEnum.None, TooltipText = "ui.map.layer_tip" };
        box.Toggled += on =>
        {
            UserSettings.SetMapLayerShown(layer, on);
            Redraw();
        };
        _layerBoxes[layer] = box;
        item.AddChild(box);
        item.AddChild(UiTheme.Dot(color, 12));
        row.AddChild(item);
    }
}
