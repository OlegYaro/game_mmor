using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Geometry;
using Core.Siege;
using Core.Sim;
using Game.Ui;
using Game.World;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The build mode and the building selection on the map (FR-BUILD-01, FR-BUILD-13). While a building is chosen the cursor shows
/// its footprint (green when <see cref="Construction.CheckPlacement"/> accepts the tile, red with a reason otherwise); the left
/// button sends <see cref="PlaceBuildingCommand"/> (or <see cref="MoveBuildingCommand"/> when moving), the right button and Esc
/// leave; Esc, the right button and B are the ways out. <see cref="Confirm"/> does not end the mode (ADR 0010, «Стены: автосоединение
/// и непрерывная стройка»); since UI v2 wave 6 (CONTROLS §4.5 A) a click places one building and leaves the mode unless Shift is held
/// («Shift ещё одну»); the settlement center and a move always end it. Walls, gates and towers are dragged out along a line (the line is
/// the repeat). Step 3a: the clearing tool and the road tool (<see cref="BeginRoad"/>: a road along a dragged line, a square as a dragged
/// rectangle) are modes of the same node; wave 3а.5 adds the ring tool (<see cref="BeginRing"/>: a dragged rectangle becomes a wall ring with
/// towers and gates, one <see cref="PlaceRingCommand"/>). The plate at the cursor (<see cref="GhostPlate"/>) names the building, its price and Core's refusal. Outside the mode a left click on a building selects it (<see cref="BuildingSelection"/>), a click on empty ground
/// clears the selection and still reaches the hero.
/// </summary>
/// <remarks>
/// <para>Anchor: the tile under the cursor is the footprint's top-left tile (smallest x and y, the top of the diamond); a quarter
/// turn (R) keeps that tile and swaps width and height.</para>
/// <para>Input: everything is read in <c>_Input</c> and a consumed event is marked handled, so <c>_UnhandledInput</c> handlers
/// (the hero control) never see it. Mouse events over a GUI control are left alone. B raises <see cref="ToggleRequested"/>; keys
/// 1-3, Space and F2 are not used. Placement validity is never computed here: it is Core's answer.</para>
/// </remarks>
public partial class BuildMode : Node
{
    private const int TooltipLayer = 10;

    private readonly HashSet<MouseButton> _swallowRelease = [];
    private WorldView? _view;
    private GameInputState? _input;
    private BuildingSelection? _selection;
    private FootprintOverlay? _overlay;
    private Action<ISimCommand>? _send;
    private Simulation? _sim;
    private GhostPlate? _tooltip;
    private BuildingDef? _def;
    private bool _hasAnchor;
    private int _anchorX;
    private int _anchorY;
    private (int X, int Y, int Rotation, long Tick) _lastPreview = (-1, -1, -1, -1);
    private bool _dragging;
    private int _dragX;
    private int _dragY;
    private readonly List<LineTile> _lineTiles = [];
    private bool _clearing;
    private bool _clearDragging;
    private bool _road;
    private bool _roadDragging;
    private bool _ring;
    private bool _ringDragging;
    private readonly List<(int X, int Y, int Rotation)> _gates = [];

    /// <summary>
    /// Raised when the player presses B. The build menu listens and opens or closes itself. When nobody listens, B starts the
    /// mode for <see cref="LastBuildingId"/> instead. While the mode is active, B leaves it before the event is raised.
    /// </summary>
    public event Action? ToggleRequested;

    /// <summary>Raised with a translation key when the mode refuses to start (a move of a building that is not the player's).</summary>
    public event Action<string>? Refused;

    /// <summary>Raised after the mode started or ended (<see cref="IsActive"/> tells which).</summary>
    public event Action? ActiveChanged;

    /// <summary>True while a building is being placed or moved, an area is being marked for clearing, a road is being laid or a ring set out.</summary>
    public bool IsActive => _def is not null || _clearing || _road || _ring;

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): true while the ring tool is on («Кольцо»): a rectangle dragged with the left button becomes a wall ring —
    /// towers at the corners, gates over the roads, walls on the rest — in one order (<see cref="PlaceRingCommand"/>).
    /// </summary>
    public bool IsRing => _ring;

    /// <summary>Core's plan for the ring under the cursor or being dragged (<see cref="Rings.Plan"/>); null when none.</summary>
    public RingPlan? RingPreview { get; private set; }

    /// <summary>
    /// Step 3a (A1-18, A1-19): true while the road tool is on («Дорога», «Площадь»): a drag with the left button lays a line (or, for a
    /// square, fills a rectangle) of <see cref="RoadKind"/>, or takes built roads away (<see cref="RoadRemoves"/>); R turns to the next choice.
    /// </summary>
    public bool IsRoad => _road;

    /// <summary>True when the road tool fills a rectangle (a square) instead of a line.</summary>
    public bool RoadArea { get; private set; }

    /// <summary>The road class the tool lays.</summary>
    public Core.Tiles.RoadClass RoadKind { get; private set; }

    /// <summary>True when the road tool takes built roads away.</summary>
    public bool RoadRemoves { get; private set; }

    /// <summary>Core's plan for the road under the cursor or being dragged (<see cref="BuiltRoads.Plan"/>); null when none.</summary>
    public RoadPlan? RoadPreview { get; private set; }

    /// <summary>Step 3a (A1-18): the gates (top-left tile, rotation) a dragged wall line puts over the built roads it crosses, sent after its walls.</summary>
    public IReadOnlyList<(int X, int Y, int Rotation)> LineGates => _gates;

    /// <summary>
    /// Step 3a (A1-16): true while the clearing tool is on («Расчистить участок»): a rectangle dragged with the left button marks the
    /// trees, rocks and bushes in it for the residents (<see cref="ClearAreaCommand"/>).
    /// </summary>
    public bool IsClearing => _clearing;

    /// <summary>The area of the clearing tool under the cursor or being dragged (top-left tile and size); zero size when none.</summary>
    public (int X, int Y, int Width, int Height) ClearArea { get; private set; }

    /// <summary>How many tiles a release would mark now (Core's <see cref="Clearing.Markable"/>, within the orders' limit).</summary>
    public int ClearMarkable { get; private set; }

    /// <summary>Id of the building being placed or moved; null when inactive.</summary>
    public string? BuildingId => _def?.Id;

    /// <summary>The building being moved, or <see cref="EntityId.None"/> when placing a new one.</summary>
    public EntityId MovingBuilding { get; private set; }

    /// <summary>Quarter turns of the footprint, 0 to 3.</summary>
    public int Rotation { get; private set; }

    /// <summary>True when the chosen building is dragged out in a line (a wall, a gate or a tower: level 1 has that defense kind) and is not being moved.</summary>
    public bool IsLineBuilding => _def is not null && IsLineDef(_def) && MovingBuilding == EntityId.None;

    /// <summary>True for the fortification types that are dragged out in a line: walls (tile by tile), gates and towers (a footprint after a footprint).</summary>
    public static bool IsLineDef(BuildingDef def) => def.Levels[0].Defense?.Kind is "wall" or "gate" or "tower";

    /// <summary>True while the left button is held down on a line building.</summary>
    public bool IsDragging => _dragging;

    /// <summary>The pieces of the line being dragged, in placement order, with Core's verdict for each (<see cref="LineState"/>).</summary>
    public IReadOnlyList<LineTile> LineTiles => _lineTiles;

    /// <summary>How many pieces of the line being dragged are valid and affordable: the number a release would place.</summary>
    public int LineAffordable => _lineTiles.Count(t => t.State == LineState.Ok);

    /// <summary>The building type chosen last (also after the mode ended); null before the first choice.</summary>
    public string? LastBuildingId { get; private set; }

    /// <summary>Core's verdict for the footprint at the last previewed tile.</summary>
    public PlacementResult Placement { get; private set; }

    /// <summary>True when a tile under the cursor was checked since the mode started (or the last rotation).</summary>
    public bool HasPreview => _hasAnchor;

    /// <summary>Asks whether a resident is drawn in front of the building at the viewport position (set by the owner; may be null).</summary>
    public Func<Vector2, float, bool>? ResidentInFront { get; set; }

    /// <summary>Connects the mode to the world, the shared flags, the selection, the overlay and the command sink (<c>SimulationHost.Send</c>).</summary>
    public void Attach(WorldView view, GameInputState input, BuildingSelection selection, FootprintOverlay overlay, Action<ISimCommand> send)
    {
        _view = view;
        _input = input;
        _selection = selection;
        _overlay = overlay;
        _send = send;
        if (_tooltip is null)
        {
            // UI v2 wave 6: the plate at the cursor (the name, the price as chips, the refusal or the hint, the keys) on the layer's
            // scaled interface root (ADR 0032), so it follows the interface scale and the style.
            var layer = new CanvasLayer { Layer = TooltipLayer };
            _tooltip = new GhostPlate { Name = "GhostPlate" };
            AddChild(layer);
            Ui.Kit.UiRoot.Attach(layer).AddChild(_tooltip);
        }
    }

    /// <summary>Starts placing a new building of type <paramref name="buildingId"/>. False for an unknown id or when no game runs.</summary>
    public bool Begin(string buildingId)
    {
        if (_view?.Simulation is not { World: not null } sim || !sim.Content.TryGet(buildingId, out BuildingDef def))
        {
            return false;
        }

        Start(sim, def, EntityId.None, 0);
        return true;
    }

    /// <summary>Starts moving an existing building (FR-BUILD-13): the footprint follows the cursor, a click sends the move. False when it is not a building.</summary>
    public bool BeginMove(EntityId building)
    {
        if (_view?.Simulation is not { World: { } world } sim || !world.Buildings.TryGet(building, out Building value))
        {
            return false;
        }

        if (value.Settlement != Building.PlayerSettlement)
        {
            Refused?.Invoke("ui.build.not_yours");
            return false;
        }

        Start(sim, Construction.DefOf(sim.Content, value), building, value.Rotation);
        return true;
    }

    /// <summary>
    /// Step 3a (A1-16): turns the clearing tool on (the build shelf's «Расчистить»): the cursor shows the area, a drag with the left
    /// button marks it, the right button, Esc and B leave. False when no game runs.
    /// </summary>
    public bool BeginClear()
    {
        if (_view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        Cancel();
        _clearing = true;
        _sim = sim;
        _hasAnchor = false;
        _lastPreview = (-1, -1, -1, -1);
        if (_input is not null)
        {
            _input.BuildModeActive = true;
        }

        ActiveChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Shows the clearing area from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>)
    /// (corners in any order; a side longer than <see cref="Clearing.MaxAreaSide"/> is cut, as Core cuts it) with the tiles Core would
    /// mark. The clearing tool must be on.
    /// </summary>
    /// <returns>True when a release would mark at least one tile.</returns>
    public bool PreviewClear(int x0, int y0, int x1, int y1)
    {
        if (!_clearing || _view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        (int x, int y, int width, int height) = SiteRules.AreaOf(x0, y0, x1, y1);
        ClearArea = (x, y, width, height);
        ClearMarkable = SiteRules.MarkableNow(sim, ClearArea);
        Placement = ClearMarkable > 0 ? PlacementResult.Valid with { Clearing = ClearMarkable } : PlacementResult.Refuse(BuildResult.NothingToClear);
        _hasAnchor = true;
        _anchorX = x1;
        _anchorY = y1;
        _lastPreview = (x1, y1, 0, sim.Tick);
        _overlay?.ShowPreview(x, y, width, height, Placement);
        ShowTooltip(true);
        return ClearMarkable > 0;
    }

    /// <summary>Starts dragging the clearing area at (x, y).</summary>
    public void BeginClearDrag(int x, int y)
    {
        if (!_clearing)
        {
            return;
        }

        _clearDragging = true;
        _dragX = x;
        _dragY = y;
        PreviewClear(x, y, x, y);
    }

    /// <summary>
    /// Ends the clearing drag at (x, y): sends <see cref="ClearAreaCommand"/> for the area when Core would mark something; the tool
    /// stays with <paramref name="keep"/> (Shift), else it ends.
    /// </summary>
    /// <returns>True when the command was sent.</returns>
    public bool FinishClear(int x, int y, bool keep)
    {
        if (!_clearing || !_clearDragging || _send is null)
        {
            return false;
        }

        _clearDragging = false;
        bool marks = PreviewClear(_dragX, _dragY, x, y);
        if (marks)
        {
            (int ax, int ay, int width, int height) = ClearArea;
            _send(new ClearAreaCommand(ax, ay, width, height));
        }

        _lastPreview = (-1, -1, -1, -1);
        if (marks && !keep)
        {
            Cancel();
        }

        return marks;
    }

    /// <summary>
    /// Step 3a (A1-18, A1-19): turns the road tool on (the build shelf's «Дорога», or «Площадь» with <paramref name="area"/>): the cursor
    /// shows the tile or the drag, a release lays the road; R turns to the next class or to taking roads away; the right button, Esc and
    /// B leave. False when no game runs.
    /// </summary>
    public bool BeginRoad(bool area)
    {
        if (_view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        Cancel();
        _road = true;
        _sim = sim;
        RoadArea = area;
        RoadKind = SiteRules.FirstRoad(sim, area);
        RoadRemoves = false;
        _hasAnchor = false;
        _lastPreview = (-1, -1, -1, -1);
        if (_input is not null)
        {
            _input.BuildModeActive = true;
        }

        ActiveChanged?.Invoke();
        return true;
    }

    /// <summary>Step 3a: R in the road tool — the next class, then taking roads away, then the trail again (<see cref="SiteRules.NextRoad"/>).</summary>
    public void CycleRoad()
    {
        if (!_road)
        {
            return;
        }

        (RoadKind, RoadRemoves) = SiteRules.NextRoad(RoadKind, RoadRemoves);
        _lastPreview = (-1, -1, -1, -1);
        if (_hasAnchor)
        {
            PreviewRoad(_roadDragging ? _dragX : _anchorX, _roadDragging ? _dragY : _anchorY, _anchorX, _anchorY);
        }
    }

    /// <summary>
    /// Shows the road from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>) as Core would
    /// lay it (<see cref="BuiltRoads.Plan"/>): the tiles laid green, the ones the materials do not reach amber, the refused red. The road tool
    /// must be on.
    /// </summary>
    /// <returns>True when a release would change a tile.</returns>
    public bool PreviewRoad(int x0, int y0, int x1, int y1)
    {
        if (!_road || _view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        RoadPlan plan = BuiltRoads.Plan(sim, x0, y0, x1, y1, RoadArea, RoadKind, RoadRemoves);
        RoadPreview = plan;
        Placement = plan.Reason == BuildResult.Ok ? PlacementResult.Valid : PlacementResult.Refuse(plan.Reason);
        _hasAnchor = true;
        _anchorX = x1;
        _anchorY = y1;
        _lastPreview = (x1, y1, 0, sim.Tick);
        _lineTiles.Clear();
        foreach (RoadTile tile in plan.Tiles)
        {
            // A tile that already has as good a road shows nothing: the road is there to see.
            LineState? state = tile.State switch
            {
                RoadTileState.Lay => LineState.Ok,
                RoadTileState.OverBudget => LineState.OverBudget,
                RoadTileState.Refused => LineState.Refused,
                _ => null,
            };
            if (state is { } shown)
            {
                _lineTiles.Add(new LineTile(tile.X, tile.Y, shown, tile.Reason, -1));
            }
        }

        _overlay?.HidePreview();
        _overlay?.ClearGhosts();
        _overlay?.ShowLine(_lineTiles, 1, 1);
        ShowTooltip(true);
        return plan.Laid > 0;
    }

    /// <summary>Starts dragging the road at (x, y).</summary>
    public void BeginRoadDrag(int x, int y)
    {
        if (!_road)
        {
            return;
        }

        _roadDragging = true;
        _dragX = x;
        _dragY = y;
        PreviewRoad(x, y, x, y);
    }

    /// <summary>
    /// Ends the road drag at (x, y): sends <see cref="BuildRoadCommand"/> when Core would change a tile. The tool stays for the next road
    /// (like a wall line); the right button, Esc and B leave it.
    /// </summary>
    /// <returns>True when the command was sent.</returns>
    public bool FinishRoad(int x, int y)
    {
        if (!_road || !_roadDragging || _send is null)
        {
            return false;
        }

        _roadDragging = false;
        bool lays = PreviewRoad(_dragX, _dragY, x, y);
        if (lays)
        {
            _send(new BuildRoadCommand(_dragX, _dragY, x, y, RoadKind, RoadArea, RoadRemoves));
        }

        _lineTiles.Clear();
        _overlay?.HideLine();
        _lastPreview = (-1, -1, -1, -1);
        return lays;
    }

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): turns the ring tool on (the build shelf's «Кольцо»): the cursor shows the corner, a drag with the left
    /// button outlines the ring, the release sets it out; the right button, Esc and B leave. False when no game runs.
    /// </summary>
    public bool BeginRing()
    {
        if (_view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        Cancel();
        _ring = true;
        _sim = sim;
        _hasAnchor = false;
        _lastPreview = (-1, -1, -1, -1);
        if (_input is not null)
        {
            _input.BuildModeActive = true;
        }

        ActiveChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Shows the ring on the border of the rectangle from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>,
    /// <paramref name="y1"/>) as Core would set it out (<see cref="Rings.Plan"/>): the tiles of the pieces that go up green (amber while the
    /// stores do not hold the price: the ring waits in the queue), the refused red; the walls as see-through sprites. Before a drag (a single
    /// tile) only the corner is marked. The ring tool must be on.
    /// </summary>
    /// <returns>True when a release would set a piece out.</returns>
    public bool PreviewRing(int x0, int y0, int x1, int y1)
    {
        if (!_ring || _view?.Simulation is not { World: not null } sim)
        {
            return false;
        }

        RingPlan plan = Rings.Plan(sim, x0, y0, x1, y1);
        RingPreview = plan;
        Placement = plan.Reason == BuildResult.Ok ? PlacementResult.Valid with { Waits = !plan.Affordable } : PlacementResult.Refuse(plan.Reason);
        _hasAnchor = true;
        _anchorX = x1;
        _anchorY = y1;
        _lastPreview = (x1, y1, 0, sim.Tick);
        _lineTiles.Clear();
        var walls = new List<LineTile>();
        HashSet<(int, int)> planned = [];
        foreach (RingPiece piece in plan.Pieces.Where(p => p.Ok))
        {
            (int width, int height) = RingFootprint(sim, piece);
            foreach ((int tx, int ty) in Tiles(piece.X, piece.Y, width, height))
            {
                planned.Add((tx, ty));
            }
        }

        foreach (RingPiece piece in plan.Pieces)
        {
            (int width, int height) = RingFootprint(sim, piece);
            LineState state = !piece.Ok ? LineState.Refused : plan.Affordable ? LineState.Ok : LineState.OverBudget;
            foreach ((int tx, int ty) in Tiles(piece.X, piece.Y, width, height))
            {
                _lineTiles.Add(new LineTile(tx, ty, state, piece.Reason, -1));
            }

            if (piece.Ok && piece.Kind == RingPieceKind.Wall)
            {
                walls.Add(new LineTile(piece.X, piece.Y, LineState.Ok, BuildResult.Ok,
                    FortificationConnections.MaskAt(sim, piece.X, piece.Y, (px, py) => planned.Contains((px, py)))));
            }
        }

        if (plan.Pieces.Count == 0)
        {
            // A corner before the drag, or a refused size: the corner tile alone.
            _lineTiles.Add(new LineTile(x1, y1, plan.Reason is BuildResult.RingSize ? LineState.Ok : LineState.Refused, plan.Reason, -1));
        }

        _overlay?.HidePreview();
        _overlay?.ShowLine(_lineTiles, 1, 1);
        if (Rings.Types(sim.Content).Wall is { } wall)
        {
            _overlay?.SetGhosts(walls, wall.Id, 0);
        }

        ShowTooltip(true);
        return plan.Placed > 0;
    }

    /// <summary>Starts dragging the ring at (x, y).</summary>
    public void BeginRingDrag(int x, int y)
    {
        if (!_ring)
        {
            return;
        }

        _ringDragging = true;
        _dragX = x;
        _dragY = y;
        PreviewRing(x, y, x, y);
    }

    /// <summary>
    /// Ends the ring drag at (x, y): sends <see cref="PlaceRingCommand"/> when Core would set a piece out. The tool ends unless
    /// <paramref name="keep"/> (Shift) is held.
    /// </summary>
    /// <returns>True when the command was sent.</returns>
    public bool FinishRing(int x, int y, bool keep = false)
    {
        if (!_ring || !_ringDragging || _send is null)
        {
            return false;
        }

        _ringDragging = false;
        bool sets = PreviewRing(_dragX, _dragY, x, y);
        if (sets)
        {
            _send(new PlaceRingCommand(_dragX, _dragY, x, y));
        }

        _lineTiles.Clear();
        _overlay?.HideLine();
        _overlay?.ClearGhosts();
        _lastPreview = (-1, -1, -1, -1);
        if (sets && !keep)
        {
            Cancel();
        }

        return sets;
    }

    // The footprint of a ring's piece (a gate across a side running along y is turned).
    private static (int Width, int Height) RingFootprint(Simulation sim, RingPiece piece)
    {
        (BuildingDef? wall, BuildingDef? tower, BuildingDef? gate) = Rings.Types(sim.Content);
        BuildingDef? def = piece.Kind switch { RingPieceKind.Wall => wall, RingPieceKind.Tower => tower, _ => gate };
        return def is null ? (1, 1) : Construction.FootprintOf(def, piece.Rotation);
    }

    private static IEnumerable<(int X, int Y)> Tiles(int x, int y, int width, int height)
    {
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                yield return (tx, ty);
            }
        }
    }

    /// <summary>Leaves the mode without sending anything.</summary>
    public void Cancel()
    {
        if (!IsActive)
        {
            return;
        }

        _def = null;
        _clearing = false;
        _clearDragging = false;
        _road = false;
        _roadDragging = false;
        _ring = false;
        _ringDragging = false;
        RingPreview = null;
        RoadPreview = null;
        _gates.Clear();
        ClearArea = default;
        ClearMarkable = 0;
        MovingBuilding = EntityId.None;
        Rotation = 0;
        _hasAnchor = false;
        _dragging = false;
        _lineTiles.Clear();
        _lastPreview = (-1, -1, -1, -1);
        Placement = default;
        _overlay?.HidePreview();
        _overlay?.HideLine();
        _overlay?.ClearGhosts();
        if (_tooltip is not null)
        {
            _tooltip.Visible = false;
        }

        if (_input is not null)
        {
            _input.BuildModeActive = false;
        }

        ActiveChanged?.Invoke();
    }

    /// <summary>Turns the footprint a quarter turn when the type is rotatable; the anchor tile stays.</summary>
    public void RotateStep()
    {
        if (_def is not { Rotatable: true })
        {
            return;
        }

        Rotation = (Rotation + 1) & Construction.MaxRotation;
        if (_hasAnchor)
        {
            Preview(_anchorX, _anchorY);
        }
    }

    /// <summary>
    /// Checks the footprint with its top-left tile at (x, y) through Core and shows it (green or red). The mode must be active.
    /// </summary>
    /// <returns>True when the placement is valid.</returns>
    public bool Preview(int x, int y)
    {
        if (_def is null || _view?.Simulation is not { } sim)
        {
            return false;
        }

        _hasAnchor = true;
        _anchorX = x;
        _anchorY = y;
        _lastPreview = (x, y, Rotation, sim.Tick);

        // Step 3a: a new building is checked as an order (trees and missing materials make a waiting site, not a refusal); a move
        // keeps the strict check.
        Placement = MovingBuilding != EntityId.None
            ? Construction.CheckPlacement(sim, _def.Id, x, y, Rotation, MovingBuilding)
            : Construction.CheckOrder(sim, _def.Id, x, y, Rotation);
        (int width, int height) = Construction.FootprintOf(_def, Rotation);
        _overlay?.ShowPreview(x, y, width, height, Placement);
        // The footprint shows the building as it will look and stand, turned with the footprint (ADR 0010, «Поворот зданий:
        // картинка»): a wall already joined to the walls beside it; any other building (or a moved one, at its own level) also
        // over a red footprint.
        List<LineTile> single = [];
        if (IsLineBuilding)
        {
            BuildLine(sim, _def, x, y, x, y, Rotation, single);
            _overlay?.SetGhosts(single, _def.Id, Rotation);
        }
        else
        {
            single.Add(new LineTile(x, y, Placement.IsOk ? LineState.Ok : LineState.Refused, Placement.Reason, -1));
            int level = sim.World is { } world && world.Buildings.TryGet(MovingBuilding, out Building moving) ? moving.Level : 1;
            _overlay?.SetGhosts(single, _def.Id, Rotation, level, showRefused: true);
        }

        ShowTooltip(true);
        return Placement.IsOk;
    }

    /// <summary>
    /// Sends the placement (or move) at the previewed tile when Core accepts it. The mode stays for the next building of the same
    /// type (Esc, the right button or B leave it), except for the settlement center and for moves, which end it.
    /// </summary>
    /// <returns>True when a command was sent.</returns>
    public bool Confirm()
    {
        if (_def is null || !_hasAnchor || !Placement.IsOk || _send is null)
        {
            return false;
        }

        ISimCommand command = MovingBuilding != EntityId.None
            ? new MoveBuildingCommand(MovingBuilding, _anchorX, _anchorY, Rotation)
            : new PlaceBuildingCommand(_def.Id, _anchorX, _anchorY, Rotation);
        _send(command);
        bool keep = MovingBuilding == EntityId.None && !Construction.IsCenter(_def);
        if (keep)
        {
            // The next check runs on the tick after the command, when the new building stands.
            _lastPreview = (-1, -1, -1, -1);
        }
        else
        {
            Cancel();
        }

        return true;
    }

    /// <summary>
    /// The 4-connected line of tiles from (<paramref name="x0"/>, <paramref name="y0"/>) to (<paramref name="x1"/>, <paramref name="y1"/>):
    /// first along the longer axis, then along the other (an L). Both ends are included; a single tile when they are equal.
    /// </summary>
    public static List<(int X, int Y)> LineBetween(int x0, int y0, int x1, int y1)
    {
        List<(int X, int Y)> tiles = [(x0, y0)];
        int x = x0;
        int y = y0;
        bool horizontalFirst = Math.Abs(x1 - x0) >= Math.Abs(y1 - y0);
        for (int pass = 0; pass < 2; pass++)
        {
            bool horizontal = (pass == 0) == horizontalFirst;
            int step = horizontal ? Math.Sign(x1 - x) : Math.Sign(y1 - y);
            while (horizontal ? x != x1 : y != y1)
            {
                x += horizontal ? step : 0;
                y += horizontal ? 0 : step;
                tiles.Add((x, y));
            }
        }

        return tiles;
    }

    /// <summary>
    /// Pieces of a line from (<paramref name="x0"/>, <paramref name="y0"/>) towards (<paramref name="x1"/>, <paramref name="y1"/>) for a
    /// footprint of <paramref name="width"/> by <paramref name="height"/> tiles: top-left tiles in placement order. A one-tile
    /// footprint follows <see cref="LineBetween"/> (an L); a larger one goes straight along the longer axis, one footprint after the
    /// other, and stops before the cursor tile when the last footprint would not fit.
    /// </summary>
    public static List<(int X, int Y)> LinePieces(int x0, int y0, int x1, int y1, int width, int height)
    {
        if (width == 1 && height == 1)
        {
            return LineBetween(x0, y0, x1, y1);
        }

        List<(int X, int Y)> pieces = [];
        bool alongX = Math.Abs(x1 - x0) >= Math.Abs(y1 - y0);
        int step = alongX ? width : height;
        int length = alongX ? Math.Abs(x1 - x0) : Math.Abs(y1 - y0);
        int sign = alongX ? (x1 >= x0 ? 1 : -1) : (y1 >= y0 ? 1 : -1);
        for (int k = 0; k * step <= length; k++)
        {
            // Walking towards smaller coordinates, the next footprint starts one footprint earlier (its top-left tile moves).
            int along = k * step * sign;
            pieces.Add(alongX ? (x0 + along, y0) : (x0, y0 + along));
        }

        return pieces;
    }

    /// <summary>
    /// How many buildings of <paramref name="def"/> (its first level) the player can pay for together: the smallest quotient of
    /// <see cref="Construction.CountAvailable"/> and the cost over the cost items; <see cref="int.MaxValue"/> when it costs nothing.
    /// </summary>
    public static int AffordableCount(Simulation sim, BuildingDef def)
    {
        int count = int.MaxValue;
        foreach (ItemAmountDef item in def.Levels[0].Cost)
        {
            if (item.Count <= 0)
            {
                continue;
            }

            count = !sim.Content.TryGetId(item.Item, out DefId id) ? 0 : Math.Min(count, Construction.CountAvailable(sim, id) / item.Count);
        }

        return count;
    }

    /// <summary>
    /// Fills <paramref name="output"/> with the pieces of a line (<see cref="LinePieces"/>) checked through Core, each as valid and
    /// affordable (<see cref="LineState.Ok"/>), refused, or valid but beyond what the player can pay (<see cref="LineState.OverBudget"/>:
    /// the first <see cref="AffordableCount"/> valid pieces pass). Walls also get their neighbour mask, counting the other valid pieces of the line.
    /// Step 3a (A1-18): a wall line over a road the player built puts a gate there (<see cref="BuiltRoads.GateAcross"/>, checked by Core with the
    /// line's walls as planned): its pieces become <see cref="LineState.Gate"/> and the gate goes to <paramref name="gates"/>.
    /// </summary>
    public static void BuildLine(Simulation sim, BuildingDef def, int x0, int y0, int x1, int y1, int rotation, List<LineTile> output,
        List<(int X, int Y, int Rotation)>? gates = null)
    {
        gates?.Clear();
        output.Clear();
        (int width, int height) = Construction.FootprintOf(def, rotation);
        int budget = AffordableCount(sim, def);
        int accepted = 0;
        HashSet<(int, int)> planned = [];
        foreach ((int tx, int ty) in LinePieces(x0, y0, x1, y1, width, height))
        {
            // Step 3a: as an order, so a wall goes over the trees (its piece waits for the clearing); the budget still decides.
            PlacementResult result = Construction.CheckOrder(sim, def.Id, tx, ty, rotation);
            LineState state = result.Reason switch
            {
                BuildResult.Ok => accepted < budget ? LineState.Ok : LineState.OverBudget,
                BuildResult.NotEnoughMaterials => LineState.OverBudget,
                _ => LineState.Refused,
            };
            if (state == LineState.Ok)
            {
                accepted++;
                planned.Add((tx, ty));
            }

            output.Add(new LineTile(tx, ty, state, result.Reason, -1));
        }

        if (def.Levels[0].Defense?.Kind == "wall" && sim.World is { Tiles.BuiltRoadTiles: > 0 })
        {
            PutGates(sim, output, planned, gates);
        }

        if (def.Levels[0].Defense?.Kind == "wall")
        {
            for (int i = 0; i < output.Count; i++)
            {
                LineTile tile = output[i];
                if (tile.State == LineState.Ok)
                {
                    output[i] = tile with { Join = FortificationConnections.MaskAt(sim, tile.X, tile.Y, (px, py) => planned.Contains((px, py))) };
                }
            }
        }
    }

    // Step 3a (A1-18): every wall piece refused on a built road gets a gate along the line over it (and the next piece while the gate is
    // longer); Core checks the gate with the line's other walls as planned. The covered pieces leave `planned` and become Gate pieces.
    private static void PutGates(Simulation sim, List<LineTile> output, HashSet<(int, int)> planned, List<(int X, int Y, int Rotation)>? gates)
    {
        BuildingDef? gate = sim.Content.Buildings.FirstOrDefault(b => b.PlayerBuildable && b.Levels[0].Defense?.Kind == "gate");
        if (gate is null)
        {
            return;
        }

        List<(int X, int Y)> line = [.. output.Select(t => (t.X, t.Y))];
        var covered = new HashSet<int>();
        for (int i = 0; i < output.Count; i++)
        {
            if (output[i].Reason != BuildResult.OnRoad || covered.Contains(i) || BuiltRoads.GateAcross(gate, line, i, covered.Contains) is not { } at)
            {
                continue;
            }

            bool Planned(int px, int py)
            {
                int j = line.IndexOf((px, py));
                return j >= 0 && (j < at.First || j > at.Last) && planned.Contains((px, py));
            }

            PlacementResult check = Construction.CheckOrder(sim, gate.Id, at.X, at.Y, at.Rotation, Planned);
            if (!check.IsOk)
            {
                output[i] = output[i] with { Reason = check.Reason };
                continue;
            }

            for (int j = at.First; j <= at.Last; j++)
            {
                covered.Add(j);
                planned.Remove((output[j].X, output[j].Y));
                output[j] = output[j] with { State = LineState.Gate, Reason = BuildResult.Ok };
            }

            gates?.Add((at.X, at.Y, at.Rotation));
        }
    }

    /// <summary>Starts a drag at (x, y): the line grows with the cursor until the button is released.</summary>
    public void BeginDrag(int x, int y)
    {
        if (!IsLineBuilding)
        {
            return;
        }

        _dragging = true;
        _dragX = x;
        _dragY = y;
        UpdateLine(x, y);
    }

    /// <summary>
    /// Re-checks every piece of the line from the drag start to (x, y) through Core and shows it, with the pieces beyond the
    /// budget in amber. Placement becomes the first refusal, or the valid answer when every piece passes.
    /// </summary>
    public void UpdateLine(int x, int y)
    {
        if (!_dragging || _def is null || _view?.Simulation is not { } sim)
        {
            return;
        }

        BuildLine(sim, _def, _dragX, _dragY, x, y, Rotation, _lineTiles, _gates);
        PlacementResult first = PlacementResult.Valid;
        foreach (LineTile tile in _lineTiles)
        {
            if (tile.State == LineState.Refused)
            {
                first = PlacementResult.Refuse(tile.Reason);
                break;
            }
        }

        _hasAnchor = true;
        _anchorX = x;
        _anchorY = y;
        _lastPreview = (x, y, Rotation, sim.Tick);
        Placement = first;
        (int width, int height) = Construction.FootprintOf(_def, Rotation);
        _overlay?.HidePreview();
        _overlay?.ShowLine(_lineTiles, width, height);
        _overlay?.SetGhosts(_lineTiles, _def.Id, Rotation);
        ShowTooltip(true);
    }

    /// <summary>
    /// Ends a drag at (x, y): one <see cref="PlaceBuildingCommand"/> per piece of the line that Core accepted at the check and the
    /// player can pay for, in line order (Core checks each command again). The mode stays for the next line.
    /// </summary>
    /// <returns>The number of commands sent.</returns>
    public int FinishDrag(int x, int y)
    {
        if (!_dragging || _def is null || _send is null)
        {
            return 0;
        }

        UpdateLine(x, y);
        int sent = 0;
        foreach (LineTile tile in _lineTiles)
        {
            if (tile.State == LineState.Ok)
            {
                _send(new PlaceBuildingCommand(_def.Id, tile.X, tile.Y, Rotation));
                sent++;
            }
        }

        // Step 3a (A1-18): the gates over the roads go after the walls they stand between (Core checks them in that order).
        if (_gates.Count > 0 && _view?.Simulation?.Content.Buildings.FirstOrDefault(b => b.PlayerBuildable && b.Levels[0].Defense?.Kind == "gate") is { } gate)
        {
            foreach ((int gx, int gy, int rotation) in _gates)
            {
                _send(new PlaceBuildingCommand(gate.Id, gx, gy, rotation));
                sent++;
            }
        }

        _gates.Clear();
        _dragging = false;
        _lineTiles.Clear();
        _overlay?.HideLine();
        _overlay?.ClearGhosts();
        _lastPreview = (-1, -1, -1, -1);
        return sent;
    }

    public override void _ExitTree()
    {
        Cancel();
    }

    public override void _Process(double delta)
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            _sim = sim;
            Cancel();
            _selection?.Clear();
        }

        if (sim?.World is not { } world)
        {
            return;
        }

        if (_selection is { Selected.IsValid: true } selection && !world.Buildings.Has(selection.Selected))
        {
            selection.Clear();
        }

        if (!IsActive || _view is null)
        {
            return;
        }

        if (_input?.WorldInputBlocked == true || IsOverGui() || !WorldPicker.TryPickTile(_view, GetViewport().GetMousePosition(), out int x, out int y))
        {
            _overlay?.HidePreview();
            if (!_dragging)
            {
                _overlay?.ClearGhosts();
            }

            ShowTooltip(false);
            _lastPreview = (-1, -1, -1, -1);
            return;
        }

        if (_clearing)
        {
            if (_lastPreview != (x, y, 0, sim.Tick))
            {
                PreviewClear(_clearDragging ? _dragX : x, _clearDragging ? _dragY : y, x, y);
            }

            return;
        }

        if (_road)
        {
            if (_lastPreview != (x, y, 0, sim.Tick))
            {
                PreviewRoad(_roadDragging ? _dragX : x, _roadDragging ? _dragY : y, x, y);
            }

            return;
        }

        if (_ring)
        {
            // A ring checks every piece: once per tile moved, or once a second while the cursor stands (the stores change).
            if (_lastPreview.X != x || _lastPreview.Y != y || sim.Tick - _lastPreview.Tick >= 10)
            {
                PreviewRing(_ringDragging ? _dragX : x, _ringDragging ? _dragY : y, x, y);
            }

            return;
        }

        if (_lastPreview != (x, y, Rotation, sim.Tick))
        {
            if (_dragging)
            {
                UpdateLine(x, y);
            }
            else
            {
                // Step 3a (A1-18): the ghost goes up to the road next to the cursor, unless Alt is held.
                (int sx, int sy) = SnapToRoad(x, y, Input.IsKeyPressed(Key.Alt));
                Preview(sx, sy);
                _lastPreview = (x, y, Rotation, sim.Tick);
            }
        }
    }

    /// <summary>
    /// Step 3a (A1-18 «вход прилипает к дороге»): the tile the ghost stands on when the cursor points at (<paramref name="x"/>,
    /// <paramref name="y"/>): moved up to a road the player built at most <c>entranceSnapTiles</c> away (<see cref="Entrances.Snap"/>),
    /// when Core accepts that place; the pointed tile itself with <paramref name="free"/> (Alt), far from any road, or when the place by
    /// the road is refused.
    /// </summary>
    public (int X, int Y) SnapToRoad(int x, int y, bool free = false)
    {
        if (free || _def is null || IsLineBuilding || _view?.Simulation is not { } sim)
        {
            return (x, y);
        }

        (int sx, int sy) = Entrances.Snap(sim, _def, x, y, Rotation);
        if ((sx, sy) == (x, y))
        {
            return (x, y);
        }

        PlacementResult snapped = MovingBuilding != EntityId.None
            ? Construction.CheckPlacement(sim, _def.Id, sx, sy, Rotation, MovingBuilding)
            : Construction.CheckOrder(sim, _def.Id, sx, sy, Rotation);
        return snapped.IsOk ? (sx, sy) : (x, y);
    }

    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                OnKey(key);
                break;
            case InputEventMouseButton button:
                OnMouse(button);
                break;
        }
    }

    private void Start(Simulation sim, BuildingDef def, EntityId moving, int rotation)
    {
        bool wasActive = IsActive;
        _def = def;
        MovingBuilding = moving;
        Rotation = def.Rotatable ? rotation : 0;
        LastBuildingId = def.Id;
        _hasAnchor = false;
        _lastPreview = (-1, -1, -1, -1);
        _sim = sim;
        if (_input is not null)
        {
            _input.BuildModeActive = true;
        }

        if (!wasActive)
        {
            ActiveChanged?.Invoke();
        }
    }

    private void OnKey(InputEventKey key)
    {
        if (_input?.WorldInputBlocked == true || key.CtrlPressed || key.AltPressed || key.MetaPressed || IsTyping())
        {
            return;
        }

        if (key.PhysicalKeycode == Key.B)
        {
            if (IsActive)
            {
                Cancel();
                ToggleRequested?.Invoke();
            }
            else if (ToggleRequested is not null)
            {
                ToggleRequested.Invoke();
            }
            else if (LastBuildingId is not null)
            {
                Begin(LastBuildingId);
            }

            Consume();
        }
        else if (IsActive && key.Keycode == Key.Escape)
        {
            Cancel();
            Consume();
        }
        else if (IsActive && key.PhysicalKeycode == Key.R)
        {
            if (_road)
            {
                CycleRoad(); // step 3a: R turns the road tool to the next class
            }
            else
            {
                RotateStep();
            }

            Consume();
        }
    }

    private void OnMouse(InputEventMouseButton button)
    {
        if (!button.Pressed)
        {
            if (_clearDragging && button.ButtonIndex == MouseButton.Left)
            {
                // Step 3a: the release marks the dragged area (or the last previewed corner when the cursor left the map).
                if (_view is not null && WorldPicker.TryPickTile(_view, button.Position, out int cx, out int cy))
                {
                    FinishClear(cx, cy, button.ShiftPressed);
                }
                else
                {
                    FinishClear(_anchorX, _anchorY, button.ShiftPressed);
                }
            }

            if (_roadDragging && button.ButtonIndex == MouseButton.Left)
            {
                // Step 3a: the release lays the road (or at the last previewed tile when the cursor left the map).
                if (_view is not null && WorldPicker.TryPickTile(_view, button.Position, out int ox, out int oy))
                {
                    FinishRoad(ox, oy);
                }
                else
                {
                    FinishRoad(_anchorX, _anchorY);
                }
            }

            if (_ringDragging && button.ButtonIndex == MouseButton.Left)
            {
                // Step 3a, wave 3а.5: the release sets the ring out (or at the last previewed corner when the cursor left the map).
                if (_view is not null && WorldPicker.TryPickTile(_view, button.Position, out int gx, out int gy))
                {
                    FinishRing(gx, gy, button.ShiftPressed);
                }
                else
                {
                    FinishRing(_anchorX, _anchorY, button.ShiftPressed);
                }
            }

            if (_dragging && button.ButtonIndex == MouseButton.Left)
            {
                // The release ends the wall drag where the cursor is (or at the last previewed tile when it left the map).
                if (_view is not null && WorldPicker.TryPickTile(_view, button.Position, out int rx, out int ry))
                {
                    FinishDrag(rx, ry);
                }
                else
                {
                    FinishDrag(_anchorX, _anchorY);
                }
            }

            if (_swallowRelease.Remove(button.ButtonIndex))
            {
                Consume();
            }

            return;
        }

        if (button.ButtonIndex is not (MouseButton.Left or MouseButton.Right)
            || _view is null || _input?.WorldInputBlocked == true || IsOverGui())
        {
            return;
        }

        if (IsActive)
        {
            if (button.ButtonIndex == MouseButton.Right)
            {
                Cancel();
            }
            else if (WorldPicker.TryPickTile(_view, button.Position, out int x, out int y))
            {
                if (_clearing)
                {
                    BeginClearDrag(x, y);
                }
                else if (_road)
                {
                    BeginRoadDrag(x, y);
                }
                else if (_ring)
                {
                    BeginRingDrag(x, y);
                }
                else if (IsLineBuilding)
                {
                    BeginDrag(x, y);
                }
                else
                {
                    // UI v2 wave 6 (CONTROLS §4.5 A): a click places one building and leaves the mode; Shift keeps it for one more.
                    (int sx, int sy) = SnapToRoad(x, y, button.AltPressed); // step 3a (A1-18): the click builds where the ghost stood
                    Preview(sx, sy);
                    if (Confirm() && !button.ShiftPressed && IsActive)
                    {
                        Cancel();
                    }
                }
            }

            _swallowRelease.Add(button.ButtonIndex);
            Consume();
            return;
        }

        if (button.ButtonIndex == MouseButton.Left)
        {
            SelectAt(button.Position);
        }
    }

    // Selects the building on the clicked tile; a click anywhere else clears the selection and goes on to the hero.
    private void SelectAt(Vector2 screen)
    {
        if (_selection is null || _view?.Simulation?.World is not { } world)
        {
            return;
        }

        if (WorldPicker.TryPickTile(_view, screen, out int x, out int y))
        {
            EntityId occupant = world.Tiles.GetOccupant(x, y);
            if (occupant != EntityId.None && world.Buildings.Has(occupant))
            {
                // A resident drawn in front of the building (y-sort) takes the click: it is not consumed, the resident picker gets it.
                if (ResidentInFront?.Invoke(screen, IsoProjection.TileCenter(x, y).Py) == true)
                {
                    return;
                }

                _selection.Select(occupant);
                _swallowRelease.Add(MouseButton.Left);
                Consume();
                return;
            }
        }

        _selection.Clear();
    }

    private void ShowTooltip(bool visible)
    {
        if (_tooltip is null)
        {
            return;
        }

        if (!visible || !IsActive || !_hasAnchor)
        {
            _tooltip.Visible = false;
            return;
        }

        if (_view?.Simulation is not { } sim)
        {
            _tooltip.Visible = false;
            return;
        }

        if (_clearing)
        {
            // Step 3a (A1-16): how many trees and rocks the area marks, or why it marks none.
            string line = Placement.IsOk
                ? BuildingText.Format(this, "build.hint.clear_area", ClearMarkable)
                : BuildingText.Format(this, "build.hint.refused", Tr("build.reason." + Construction.NameOf(Placement.Reason)));
            _tooltip.ShowClear(line, !Placement.IsOk, _clearDragging);
            _tooltip.Follow(GetViewport().GetMousePosition());
            return;
        }

        if (_road && RoadPreview is { } plan)
        {
            // Step 3a (A1-18, A1-19): the class, the price of what the drag lays (a tile's before a drag), and how many tiles.
            IReadOnlyList<ItemAmountDef> cost = RoadRemoves ? []
                : _roadDragging || plan.Laid > 1 ? plan.Cost
                : BuiltRoads.DefOf(sim.Content, RoadKind)?.Cost ?? [];
            string hints = string.Join('\n', SiteRules.RoadHints(plan).Select(h =>
                BuildingText.Format(this, h.Key, [.. h.Args.Select(a => a is string key ? (object)Tr(key) : a)])));
            string icon = RoadRemoves ? "order_release" : RoadArea ? "group_stone" : "order_march";
            _tooltip.ShowRoad(sim, SiteRules.RoadNameKey(RoadKind, RoadRemoves), icon, cost, hints, !Placement.IsOk, _roadDragging);
            _tooltip.Follow(GetViewport().GetMousePosition());
            return;
        }

        if (_ring && RingPreview is { } ring)
        {
            // Step 3a, wave 3а.5 (A1-27): the pieces, the gaps, the price of the whole ring and whether it waits in the queue; a hint before the drag.
            string lines = !_ringDragging ? Tr("build.hint.ring_start")
                : string.Join('\n', SiteRules.RingHints(ring, Blueprints.WaitingForMaterials(sim), sim.Content.Construction.BlueprintLimit).Select(h =>
                    BuildingText.Format(this, h.Key, [.. h.Args.Select(a => a is string key ? (object)Tr(key) : a)])));
            bool refused = _ringDragging && ring.Reason != BuildResult.Ok;
            _tooltip.ShowRing(sim, _ringDragging ? ring.Cost : [], lines, refused, waits: _ringDragging && !ring.Affordable, _ringDragging);
            _tooltip.Follow(GetViewport().GetMousePosition());
            return;
        }

        string text;
        bool good = Placement.IsOk;
        if (_dragging)
        {
            (text, good) = LineText(sim);
        }
        else
        {
            string hintKey = MovingBuilding != EntityId.None ? "build.hint.move_short"
                : IsLineBuilding ? "build.hint.line_short"
                : "build.hint.place_short";
            text = Placement.IsOk ? WaitText(sim) + Tr(hintKey) : BuildingText.Format(this, "build.hint.refused", Tr("build.reason." + Construction.NameOf(Placement.Reason)));
        }

        _tooltip.ShowFor(sim, _def!, text, !good, MovingBuilding != EntityId.None, _dragging, waits: good && !_dragging && !Placement.IsReady,
            cost: _dragging ? null : PriceHere(sim));
        _tooltip.Follow(GetViewport().GetMousePosition());
    }

    /// <summary>
    /// Step 3a (A1-26): the price the plate shows at the previewed place — the level-1 cost less the posad's discount there for a new
    /// building, what a house placed with that discount pays to move out of the posad for a move (nothing for any other move).
    /// </summary>
    public IReadOnlyList<ItemAmountDef> PriceHere(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (_def is null || !_hasAnchor)
        {
            return [];
        }

        if (MovingBuilding != EntityId.None)
        {
            return sim.World is { } world && world.Buildings.TryGet(MovingBuilding, out Building moving)
                ? Construction.MoveSurcharge(sim, moving, _anchorX, _anchorY, Rotation)
                : [];
        }

        // An accepted place carries its discount; a refused one is asked again, so the price is right over a red footprint too.
        int discount = Placement.IsOk ? Placement.Discount : Construction.PosadDiscountAt(sim, _def, _anchorX, _anchorY, Rotation);
        return Construction.FirstCost(_def, discount);
    }

    // Step 3a: what an accepted order will wait for, a line each («Расчистка: 3 …», «Чертёж 2 из 8 …»), or nothing for a ready site.
    private string WaitText(Simulation sim)
    {
        string text = string.Empty;

        // Step 3a, wave 3а.5 (A1-25): a field says whether its land is good.
        if (_def is not null && MovingBuilding == EntityId.None && Core.Economy.GoodLand.IsField(_def) && sim.World is { } world)
        {
            int bonus = Core.Economy.GoodLand.BonusPercent(sim.Content, world, _def, _anchorX, _anchorY, Rotation);
            text += (bonus > 0 ? BuildingText.Format(this, "build.hint.good_land", bonus) : Tr("build.hint.plain_land")) + "\n";
        }

        // Step 3a (A1-26): a house outside the walls is cheaper (and robbed first); one carried out of the posad pays the discount back.
        if (Placement.Discount > 0)
        {
            text += BuildingText.Format(this, "build.hint.posad", Placement.Discount / 10) + "\n";
        }
        else if (MovingBuilding != EntityId.None && PriceHere(sim).Count > 0)
        {
            text += Tr("build.hint.move_surcharge") + "\n";
        }

        // Step 3a (A1-18): the ghost stands by a road the player built, its entrance on that side.
        if (_def is not null && !IsLineBuilding && sim.World is { } land)
        {
            (int width, int height) = Construction.FootprintOf(_def, Rotation);
            if (Entrances.Of(land, _anchorX, _anchorY, width, height) is not null)
            {
                text += Tr("build.hint.entrance") + "\n";
            }
        }

        foreach ((string key, object[] args) in SiteRules.WaitHints(Placement, Blueprints.WaitingForMaterials(sim), sim.Content.Construction.BlueprintLimit))
        {
            text += BuildingText.Format(this, key, args) + "\n";
        }

        return text;
    }

    /// <summary>The plate at the cursor (UI v2 wave 6), or null before <see cref="Attach"/>.</summary>
    public GhostPlate? Plate => _tooltip;

    // The hint over a line being dragged: how many pieces, what they cost against what the player has, and what the budget leaves out.
    private (string Text, bool Good) LineText(Simulation sim)
    {
        int count = LineAffordable;
        int over = _lineTiles.Count(t => t.State == LineState.OverBudget);
        if (count == 0 && _gates.Count == 0)
        {
            string reason = over > 0 ? "not_enough_materials" : Construction.NameOf(Placement.IsOk ? BuildResult.Occupied : Placement.Reason);
            return (Tr("build.reason." + reason), false);
        }

        List<string> parts = [];
        foreach (ItemAmountDef item in _def!.Levels[0].Cost)
        {
            int have = sim.Content.TryGetId(item.Item, out DefId id) ? Construction.CountAvailable(sim, id) : 0;
            parts.Add(BuildingText.Format(this, "build.line.item", Tr("item." + item.Item + ".name"), item.Count, count, item.Count * count, have));
        }

        string text = $"{Tr("building." + _def.Id + ".name")} ×{count}: {string.Join(", ", parts)}";
        if (over > 0)
        {
            text += "\n" + BuildingText.Format(this, "build.line.over", over);
        }

        if (_gates.Count > 0)
        {
            text += "\n" + BuildingText.Format(this, "build.line.gates", _gates.Count); // step 3a: gates over the roads
        }

        return (text + "\n" + Tr("build.hint.line_drag"), over == 0);
    }

    private bool IsOverGui() => GetViewport().GuiGetHoveredControl() is not null;

    private bool IsTyping() => GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;

    private void Consume() => GetViewport().SetInputAsHandled();
}

/// <summary>How one piece of a dragged line fares: placeable and affordable, refused by Core, or placeable but beyond the player's stock.</summary>
public enum LineState
{
    /// <summary>Core accepts the piece and the player can pay for it together with the pieces before it.</summary>
    Ok,

    /// <summary>Core refuses the piece (its reason is in <see cref="LineTile.Reason"/>).</summary>
    Refused,

    /// <summary>Core would accept the piece, but the materials do not stretch that far; it is not sent.</summary>
    OverBudget,

    /// <summary>Step 3a (A1-18): a wall piece over a built road (or beside one) that a gate takes the place of; the gate is sent after the walls.</summary>
    Gate,
}

/// <summary>One piece of a dragged line: its top-left tile, the verdict, Core's reason, and what joins it to its neighbours (a wall's neighbour mask, -1 otherwise).</summary>
public readonly record struct LineTile(int X, int Y, LineState State, BuildResult Reason, int Join)
{
    /// <summary>True when the piece is placed on release.</summary>
    public bool Ok => State == LineState.Ok;
}
