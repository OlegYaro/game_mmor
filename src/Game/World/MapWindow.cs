using Core.Economy;
using Core.Entities;
using Core.Geometry;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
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
/// The panes of the hub «Мир и войско» that outlive its window (UI v2 wave 5): they wait under <paramref name="Parking"/> while the hub is
/// closed, so the game root can wire them once.
/// </summary>
/// <param name="Parking">A hidden control that holds them while the hub is closed.</param>
/// <param name="Army">The army (its squads' column and the tab «Войско»).</param>
/// <param name="Factions">The embassies (the tab «Посольства»).</param>
public sealed record WorldHubParts(Control Parking, ArmyPane Army, FactionsPane Factions);

/// <summary>
/// The hub «Мир и войско» (M; UI v2 wave 5, CONTROLS §3, mockup 06_world; FR-UI-01, FR-UI-11, the world map mode
/// <see cref="Gameplay.InputMode.WorldMap"/>): one hub window right of the dock, the town visible round it. Its head: the title, the key,
/// the tabs «Карта» (M), «Посольства» (O) and «Войско» (V) and the army in one line (soldiers, wages, strength of a campaign). Left, the
/// squads as banners (<see cref="ArmyPane.Squads"/>), «Набрать отряд», the Great Horde's strip and the chief who leads. Centre, the map
/// with the names of the explored settlements, chests, ruins and lairs; the wheel (high-resolution wheels by their part steps), a pinch
/// and a Ctrl or Cmd two-finger scroll zoom around the pointer, a drag or a two-finger scroll pans (ADR 0031); under it the layer filter
/// and the zoom buttons, and on «Посольства» or «Войско» their pane. Right, the target's dossier: a camp picked on its marker
/// (<see cref="TargetCard"/>: its strength, what to do with it, «Выступить» — the player's own raid), another place
/// (<see cref="PlaceCard"/>) or the trip of the hero (<see cref="TravelPanel"/>, a click on the map picks it). Esc, M, the cross or a click
/// beside the window close it. It draws through <see cref="MinimapView.DrawMapOn"/>, so it shows exactly what the minimap knows.
/// </summary>
public partial class MapWindow : Control
{
    /// <summary>Tab «Карта».</summary>
    public const int MapTab = 0;

    /// <summary>Tab «Посольства».</summary>
    public const int FactionsTab = 1;

    /// <summary>Tab «Войско».</summary>
    public const int ArmyTab = 2;

    /// <summary>How near (local pixels) a click must fall to a settlement's marker to pick it as a target (iteration 2, Б9).</summary>
    public const float MarkerPickPixels = 14f;

    private const int FramesPerRefresh = 6;

    private static readonly string[] _tabKeys = ["ui.world.tab.map", "ui.world.tab.factions", "ui.world.tab.army"];

    private MinimapView _minimap = null!;
    private MapViewState _view = null!;
    private PanelContainer _panel = null!;
    private MapCanvas _canvas = null!;
    private readonly Dictionary<MapLayer, MapLayerToggle> _layerToggles = [];
    private TravelPanel _travel = null!;
    private TargetCard _card = null!;
    private PlaceCard _place = null!;
    private HordeStrip _horde = null!;
    private KitTabBar _tabs = null!;
    private ScrollContainer _strip = null!;
    private VBoxContainer _stripColumn = null!;
    private VBoxContainer _squadsSlot = null!;
    private Label _summary = null!;
    private Label _leader = null!;
    private int _frame;

    /// <summary>Creates an unbound window (the engine needs a parameterless constructor).</summary>
    public MapWindow()
    {
    }

    /// <summary>Creates the window for <paramref name="minimap"/>.</summary>
    public MapWindow(MinimapView minimap)
    {
        _minimap = minimap;
        _view = new MapViewState(minimap);
    }

    /// <summary>The strip of the Great Horde (wave 4b-4): its stage, readiness and the camps that join.</summary>
    public HordeStrip Horde => _horde;

    /// <summary>Zoom factor over the fit-to-panel scale (1 to 12).</summary>
    public float Zoom => _view.Zoom;

    /// <summary>World point at the middle of the map area, or null for the map's middle.</summary>
    public Vector2? Center => _view.Center;

    /// <summary>The icon toggle of a map layer in the filter row (pressed while the layer is shown).</summary>
    public Button LayerBox(MapLayer layer) => _layerToggles[layer];

    /// <summary>The card of the place picked on its marker (iteration 2, В11): a chest, ruins, a place of power, a site or the start.</summary>
    public PlaceCard Place => _place;

    /// <summary>The rectangle of the map area in viewport pixels.</summary>
    public Rect2 MapRect => _canvas.GetGlobalRect();

    /// <summary>The travel panel (M5 slice C5).</summary>
    public TravelPanel Travel => _travel;

    /// <summary>The card of the target (iteration 2, Б9): shown for a camp picked on its marker.</summary>
    public TargetCard Card => _card;

    /// <summary>The tab shown now.</summary>
    public int Tab { get; private set; }

    /// <summary>The army line of the head (soldiers, wages, strength).</summary>
    public string SummaryText => _summary.Text;

    /// <summary>Shows the card of settlement <paramref name="settlement"/> in place of the travel panel (0: the travel panel again).</summary>
    public void ShowSettlement(int settlement)
    {
        _card.Show(settlement);
        if (_card.Visible)
        {
            _place.Show(null);
        }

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

    /// <summary>Shows tab <paramref name="tab"/>: the map alone, or the map over the embassies or the army.</summary>
    public void ShowTab(int tab)
    {
        Tab = Math.Clamp(tab, MapTab, ArmyTab);
        _tabs.Select(Tab);
        if (_minimap.Parts is { } parts)
        {
            parts.Factions.Visible = Tab == FactionsTab;
            parts.Army.Visible = Tab == ArmyTab;
        }

        _strip.Visible = Tab != MapTab && _minimap.Parts is not null;
        _minimap.TellTab(Tab);
        Redraw();
    }

    /// <summary>The panes go back to their parking (before the window is freed).</summary>
    public void ReleaseParts()
    {
        if (_minimap.Parts is not { } parts)
        {
            return;
        }

        foreach (Control part in new Control[] { parts.Army.Squads, parts.Army, parts.Factions })
        {
            if (part.GetParent() is { } parent && parent != parts.Parking)
            {
                parent.RemoveChild(part);
                parts.Parking.AddChild(part);
            }

            part.Visible = true;
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ZIndex = 50;

        _panel = new PanelContainer { Name = "Hub", MouseFilter = MouseFilterEnum.Stop, ThemeTypeVariation = UiTheme.WindowPanel };
        AddChild(_panel);
        Resized += Fit;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _panel.AddChild(column);
        column.AddChild(BuildHead());
        column.AddChild(new HSeparator { MouseFilter = MouseFilterEnum.Ignore });

        var body = new HBoxContainer { Name = "Body", SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        column.AddChild(body);
        body.AddChild(BuildLeft());
        body.AddChild(BuildCentre());
        body.AddChild(BuildRight());
        AdoptParts();
        Fit();
        Sync();
        ShowTab(_minimap.HubTab);
        RefreshLines();
    }

    // The head: icon, title, key, tabs; the army in one line; «?» with the map's keys; the cross.
    private HBoxContainer BuildHead()
    {
        var head = new HBoxContainer { Name = "Head", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        head.AddChild(new TextureRect
        {
            Texture = WorkshopUi.WindowIcon("map"),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
        });
        Label title = UiTheme.Label("ui.world.title", UiTheme.WindowTitle);
        title.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(title);
        head.AddChild(new KeyCap("HeadKey", "M") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        _tabs = new KitTabBar("WorldTabs");
        for (int i = 0; i < _tabKeys.Length; i++)
        {
            _tabs.Add("Tab" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), _tabKeys[i]);
        }

        _tabs.TabChosen += ShowTab;
        head.AddChild(_tabs);
        head.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _summary = UiTheme.Label(string.Empty, UiTheme.Muted);
        _summary.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _summary.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_summary);
        head.AddChild(new KitButton("MapHelp", ButtonKind.Ghost, "?") { TooltipText = "ui.map.hint2" });
        var close = new KitButton("MapClose", ButtonKind.Icon, "×") { TooltipText = "ui.window.close" };
        close.Pressed += _minimap.ToggleExpanded;
        head.AddChild(close);
        return head;
    }

    // Left: the squads (adopted from the army pane), the Great Horde, the chief who leads.
    private ScrollContainer BuildLeft()
    {
        var scroll = new ScrollContainer
        {
            Name = "Left",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Tok.CardWidth * 2, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        var left = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(left);
        _squadsSlot = new VBoxContainer { Name = "SquadsSlot", MouseFilter = MouseFilterEnum.Ignore };
        left.AddChild(_squadsSlot);

        // Wave 4b-4 (Г7): the declared Great Horde's strip, while the Horde gathers or marches.
        _horde = new HordeStrip { Source = () => Simulation };
        left.AddChild(_horde);
        left.AddChild(UiTheme.Label("ui.world.leader", UiTheme.CapsLabel));
        var leader = new KitPanel("Leader", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.AddChild(new TextureRect
        {
            Texture = PortraitAtlas.Hero(),
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconXl, Tok.IconXl),
        });
        _leader = UiTheme.Label(string.Empty);
        _leader.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _leader.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _leader.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _leader.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_leader);
        leader.AddChild(row);
        left.AddChild(leader);
        return scroll;
    }

    // Centre: the map, the filter and the zoom under it, the tab's pane under them.
    private VBoxContainer BuildCentre()
    {
        var centre = new VBoxContainer { Name = "Centre", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        var frame = new KitPanel("MapFrame", PanelKind.Inset) { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        _canvas = new MapCanvas { Window = this, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true, MouseFilter = MouseFilterEnum.Stop };
        frame.AddChild(_canvas);
        centre.AddChild(frame);
        var under = new HBoxContainer { Name = "Under", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        HFlowContainer legend = Legend();
        legend.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        under.AddChild(legend);
        under.AddChild(ZoomButton("MapZoomOut", "−", "ui.map.zoom_out", () => ZoomCentered(-1)));
        under.AddChild(ZoomButton("MapZoomIn", "+", "ui.map.zoom_in", () => ZoomCentered(1)));
        under.AddChild(ZoomButton("MapZoomReset", "⌂", "ui.map.zoom_reset", ResetView));
        centre.AddChild(under);
        _strip = new ScrollContainer
        {
            Name = "Strip",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, Tok.CardWidth * 2),
            Visible = false,
        };
        _stripColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _strip.AddChild(_stripColumn);
        centre.AddChild(_strip);
        return centre;
    }

    // Right: the dossier — the camp's card, a place's card or the hero's trip.
    private ScrollContainer BuildRight()
    {
        var scroll = new ScrollContainer
        {
            Name = "Dossier",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(Tok.BuildingCardWidth - Tok.IconXl, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        // Iteration 2 (Б9): the card of a camp picked on its marker stands over the travel panel; one of the two shows.
        var side = new VBoxContainer { Name = "Side", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(side);
        side.AddChild(UiTheme.Label("ui.world.dossier", UiTheme.CapsLabel));
        _card = new TargetCard { Window = this, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        side.AddChild(_card);
        _place = new PlaceCard { Window = this, SizeFlagsVertical = SizeFlags.ShrinkBegin };
        side.AddChild(_place);
        _travel = new TravelPanel { Window = this, Name = "TravelPanel", SizeFlagsVertical = SizeFlags.ExpandFill };
        side.AddChild(_travel);
        return scroll;
    }

    // The army's squads into the left column, the panes of the tabs under the map.
    private void AdoptParts()
    {
        if (_minimap.Parts is not { } parts)
        {
            return;
        }

        Move(parts.Army.Squads, _squadsSlot);
        Move(parts.Factions, _stripColumn);
        Move(parts.Army, _stripColumn);

        static void Move(Control part, Node to)
        {
            part.GetParent()?.RemoveChild(part);
            to.AddChild(part);
        }
    }

    // The hub stands right of the dock and under the top bar, as wide and as tall as the canvas lets it (FINAL-SPEC §5.2).
    private void Fit()
    {
        if (_panel is null)
        {
            return;
        }

        float left = Hud.SatelliteLeft + Tok.SpaceS;
        float top = Hud.SatelliteTop;
        float width = Math.Max(Tok.CardWidth, Math.Min(Tok.WindowWidth(WindowClass.Hub), Size.X - left - Tok.SpaceS));
        float height = Math.Max(Tok.CardWidth, Math.Min(Tok.HubMaxHeight, Size.Y - top - Tok.SpaceM));
        _panel.Position = new Vector2(left, top);
        _panel.Size = new Vector2(width, height);
    }

    public override void _Process(double delta)
    {
        if (++_frame >= FramesPerRefresh)
        {
            _frame = 0;
            RefreshLines();
        }
    }

    // The head's army line, the chief who leads, the squads while the army's tab is not shown.
    private void RefreshLines()
    {
        if (Simulation is not { World: { } world } sim)
        {
            return;
        }

        List<EntityId> going = CampaignRules.DefaultFighters(sim);
        long power = going.Sum(f => (long)CampaignEstimate.FighterPower(sim, f, onWalls: false));
        _summary.Text = BuildingText.Format(this, "ui.world.summary", FoodSupply.Soldiers(sim), FoodSupply.WagesPerDay(sim), power);
        if (world.HeroEntity != EntityId.None && world.Heroes.TryGet(world.HeroEntity, out Hero hero))
        {
            HeroBonus bonus = ChiefRules.Bonus(sim);
            _leader.Text = BuildingText.Format(this, "ui.world.leader.line", ChiefRules.Level(sim), hero.Attack + bonus.Attack, hero.Defense + bonus.Defense,
                ChiefRules.HeroMaxHealth(sim, hero));
        }

        if (_minimap.Parts is { } parts && Tab != ArmyTab)
        {
            parts.Army.RefreshSquads();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        // A click beside the hub closes it.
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

    private static KitButton ZoomButton(string id, string text, string tip, Action pressed)
    {
        var button = new KitButton(id, ButtonKind.Icon, text) { TooltipText = tip };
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

            // A marker under the click: the place's card names it and the trip goes to the place itself.
            if (_minimap.PlaceNear(x, y, radius) is { } place)
            {
                _place.Show(place);
                PickTarget(place.X, place.Y);
                return;
            }

            _place.Show(null);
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
            Color color = travel.Plan.CanStart ? Tok.AccentGoldLight : Tok.StateBad;
            canvas.DrawArc(at, 9f, 0f, Mathf.Tau, 24, color, 2.5f);
            canvas.DrawLine(at + new Vector2(-4, 0), at + new Vector2(4, 0), color, 2f);
            canvas.DrawLine(at + new Vector2(0, -4), at + new Vector2(0, 4), color, 2f);
        }
    }

    // The legend doubles as the layer filter (iteration 2, В11): a row of icon toggles, the colour in the icon, the name in the tooltip.
    private HFlowContainer Legend()
    {
        var row = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddLegend(row, MapLayer.Start, MinimapView.StartColor, MinimapView.StartKey);
        AddLegend(row, MapLayer.HumanSites, MinimapView.SiteColor(Faction.Human), MinimapView.SiteKey(Faction.Human));
        AddLegend(row, MapLayer.OrcSites, MinimapView.SiteColor(Faction.Orc), MinimapView.SiteKey(Faction.Orc));
        AddLegend(row, MapLayer.Chests, MinimapView.PoiColor(PoiKind.Chest), MinimapView.PoiKey(PoiKind.Chest));
        AddLegend(row, MapLayer.Ruins, MinimapView.PoiColor(PoiKind.Ruins), MinimapView.PoiKey(PoiKind.Ruins));
        AddLegend(row, MapLayer.Lairs, MinimapView.PoiColor(PoiKind.Lair), MinimapView.PoiKey(PoiKind.Lair));
        AddLegend(row, MapLayer.Raids, MinimapView.RaidColor, "ui.map.legend.raid", MapGlyph.Ring);
        row.AddChild(new MapLayerToggle(Tok.TextMain, "ui.map.legend.view"));
        return row;
    }

    private void AddLegend(HFlowContainer row, MapLayer layer, Color color, string key, MapGlyph glyph = MapGlyph.Dot)
    {
        var toggle = new MapLayerToggle(layer, color, key, glyph);
        toggle.Toggled += _ => Redraw();
        _layerToggles[layer] = toggle;
        row.AddChild(toggle);
    }
}
