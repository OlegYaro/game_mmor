using Core.WorldGen;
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
/// The big map (FR-UI-01, MVP "map": opened by a click on the minimap or the key M): a modal layer over the whole screen that
/// dims the game and shows the map in a panel of about 85% of the screen, with the names of the explored settlements, chests,
/// ruins and lairs, a legend of the markers and the key hints. The wheel zooms around the pointer, a drag pans, a click centres
/// the camera on that point and closes the map; Esc, M, the close cross or a click on the dimmed rest close it. It draws
/// through <see cref="MinimapView.DrawMapOn"/>, so it shows exactly what the minimap knows (fog, raids, the camera).
/// </summary>
public partial class MapWindow : Control
{
    /// <summary>Share of the screen the panel takes.</summary>
    public const float ScreenShare = 0.85f;

    private const float MinZoom = 1f;
    private const float MaxZoom = 12f;
    private const float ZoomStep = 1.25f;

    private MinimapView _minimap = null!;
    private PanelContainer _panel = null!;
    private MapCanvas _canvas = null!;

    /// <summary>Creates an unbound window (the engine needs a parameterless constructor).</summary>
    public MapWindow()
    {
    }

    /// <summary>Creates the window for <paramref name="minimap"/> (added as its child).</summary>
    public MapWindow(MinimapView minimap) => _minimap = minimap;

    /// <summary>Zoom factor over the fit-to-panel scale (1 to 12).</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>World point at the middle of the map area, or null for the map's middle.</summary>
    public Vector2? Center { get; private set; }

    /// <summary>The rectangle of the map area in viewport pixels.</summary>
    public Rect2 MapRect => _canvas.GetGlobalRect();

    public override void _Ready()
    {
        TopLevel = true;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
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
        Label hint = UiTheme.Label("ui.map.hint", UiTheme.Muted);
        hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(hint);
        var close = new Button { Text = "×", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, TooltipText = "ui.window.close", CustomMinimumSize = new Vector2(40, 36) };
        close.Pressed += _minimap.ToggleExpanded;
        head.AddChild(close);
        column.AddChild(head);

        _canvas = new MapCanvas { Window = this, SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true, MouseFilter = MouseFilterEnum.Stop };
        column.AddChild(_canvas);
        column.AddChild(Legend());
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
        if (@event is InputEventKey { Pressed: true, Echo: false } key && (key.Keycode == Key.Escape || key.PhysicalKeycode == Key.M))
        {
            GetViewport().SetInputAsHandled();
            _minimap.ToggleExpanded();
        }
    }

    /// <summary>Asks the map area to draw again.</summary>
    public void Redraw() => _canvas?.QueueRedraw();

    /// <summary>Zooms by <paramref name="steps"/> wheel steps (negative: out) keeping the world point under <paramref name="local"/> in place.</summary>
    public void ZoomAt(Vector2 local, int steps)
    {
        Vector2 anchor = CurrentLayout().ToWorld(local);
        Zoom = Math.Clamp(Zoom * MathF.Pow(ZoomStep, steps), MinZoom, MaxZoom);
        if (Zoom <= MinZoom)
        {
            Center = null;
        }
        else
        {
            // Move the centre so that the world point under the pointer stays under it.
            float scale = _minimap.LayoutFor(new Rect2(Vector2.Zero, _canvas.Size), Zoom, null).Scale;
            Center = anchor - ((local - (_canvas.Size / 2)) / scale);
        }

        Redraw();
    }

    /// <summary>Moves the view by <paramref name="delta"/> local pixels.</summary>
    public void PanBy(Vector2 delta)
    {
        if (Zoom <= MinZoom)
        {
            return;
        }

        MapLayout layout = CurrentLayout();
        Center = layout.ToWorld((_canvas.Size / 2) - delta);
        Redraw();
    }

    /// <summary>The layout the map area draws with now.</summary>
    public MapLayout CurrentLayout() => _minimap.LayoutFor(new Rect2(Vector2.Zero, _canvas.Size), Zoom, Center);

    /// <summary>A click on the map: the camera goes there and the map closes.</summary>
    public void ClickAt(Vector2 local)
    {
        _minimap.CenterCamera(CurrentLayout().ToWorld(local));
        _minimap.ToggleExpanded();
    }

    /// <summary>Draws the map into the area (called from the area's draw).</summary>
    internal void DrawInto(CanvasItem canvas) => _minimap.DrawMapOn(canvas, CurrentLayout(), detailed: true);

    private HBoxContainer Legend()
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.SpaceL);
        AddLegend(row, MinimapView.StartColor, MinimapView.StartKey);
        AddLegend(row, MinimapView.SiteColor(Faction.Human), MinimapView.SiteKey(Faction.Human));
        AddLegend(row, MinimapView.SiteColor(Faction.Orc), MinimapView.SiteKey(Faction.Orc));
        AddLegend(row, MinimapView.PoiColor(PoiKind.Chest), MinimapView.PoiKey(PoiKind.Chest));
        AddLegend(row, MinimapView.PoiColor(PoiKind.Ruins), MinimapView.PoiKey(PoiKind.Ruins));
        AddLegend(row, MinimapView.PoiColor(PoiKind.Lair), MinimapView.PoiKey(PoiKind.Lair));
        AddLegend(row, MinimapView.RaidColor, "ui.map.legend.raid");
        var frame = new Panel { CustomMinimumSize = new Vector2(18, 12), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        frame.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color(0, 0, 0, 0), Colors.White, 1, 0, 0, 0));
        var view = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        view.AddThemeConstantOverride("separation", 6);
        view.AddChild(frame);
        view.AddChild(UiTheme.Label("ui.map.legend.view", UiTheme.Muted));
        row.AddChild(view);
        return row;
    }

    private static void AddLegend(HBoxContainer row, Color color, string key)
    {
        var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        item.AddThemeConstantOverride("separation", 6);
        item.AddChild(UiTheme.Dot(color, 12));
        item.AddChild(UiTheme.Label(key, UiTheme.Muted));
        row.AddChild(item);
    }
}
