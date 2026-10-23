using Core.Buildings;
using Core.Content;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Game.Gameplay;
using Godot;

namespace Game.World;

/// <summary>
/// Footprint drawings above the fog (so they stay visible at night): the build-mode preview (one translucent diamond per tile,
/// green when Core accepts the placement, red when it refuses) and the frame around the selected building. It only draws what
/// <see cref="BuildMode"/> and <see cref="BuildingSelection"/> tell it; validity comes from Core. Add it as a child of the
/// <see cref="WorldView"/> (it draws in world coordinates).
/// </summary>
/// <remarks>
/// Vein highlight: while a mine is chosen (<see cref="SetVeinHighlight"/>), the vein tiles with stock that the player has
/// explored are outlined, so the player sees where a mine can stand. Only the tiles in the camera's window are visited, and
/// the layer is redrawn when that window changes or every <see cref="VeinRefreshTicks"/> ticks (a mine takes stock, the
/// fog opens), never every frame.
/// </remarks>
public partial class FootprintOverlay : Node2D
{
    /// <summary>Draw order above the fog pass (z-index 100).</summary>
    public const int OverlayZIndex = 110;

    /// <summary>Ticks between two redraws of the vein highlight while the camera stands still.</summary>
    public const int VeinRefreshTicks = 10;

    private static readonly Color _okFill = new(0.25f, 0.85f, 0.35f, 0.45f);
    private static readonly Color _badFill = new(0.9f, 0.2f, 0.2f, 0.45f);
    private static readonly Color _badTileFill = new(1f, 0.1f, 0.1f, 0.75f);
    private static readonly Color _overFill = new(1f, 0.7f, 0.15f, 0.55f);
    private static readonly Color _overLine = new(1f, 0.85f, 0.4f, 0.95f);
    private static readonly Color _ghostTint = new(1f, 1f, 1f, 0.7f);
    private static readonly Color _okLine = new(0.6f, 1f, 0.65f, 0.95f);
    private static readonly Color _badLine = new(1f, 0.55f, 0.5f, 0.95f);
    private static readonly Color _veinFill = new(1f, 0.85f, 0.2f, 0.3f);
    private static readonly Color _veinLine = new(1f, 0.9f, 0.35f, 0.9f);
    private static readonly Color _selectionLine = new(1f, 0.9f, 0.3f, 0.95f);

    private WorldView? _view;
    private BuildingSelection? _selection;
    private bool _hasPreview;
    private readonly List<LineTile> _line = [];
    private int _lineWidth = 1;
    private int _lineHeight = 1;
    private readonly List<LineTile> _ghosts = [];
    private string _ghostBuilding = "";
    private int _ghostRotation;
    private Texture2D? _ghostAtlas;
    private int _x;
    private int _y;
    private int _width;
    private int _height;
    private PlacementResult _result;
    private (int X, int Y, int W, int H, bool Has) _drawnSelection;
    private bool _veins;
    private Rect2I _veinWindow;
    private long _veinTick = -1;
    private int _veinTiles;

    /// <summary>True while a preview is shown.</summary>
    public bool HasPreview => _hasPreview;

    /// <summary>True while the shown preview is green.</summary>
    public bool PreviewIsOk => _hasPreview && _result.IsOk;

    /// <summary>Top-left tile and size of the shown preview.</summary>
    public (int X, int Y, int Width, int Height) PreviewRect => (_x, _y, _width, _height);

    /// <summary>Selection frame currently drawn, as top-left tile and size; null when none.</summary>
    public (int X, int Y, int Width, int Height)? SelectionRect => _drawnSelection.Has ? (_drawnSelection.X, _drawnSelection.Y, _drawnSelection.W, _drawnSelection.H) : null;

    public override void _Ready()
    {
        ZIndex = OverlayZIndex;
        Name = "FootprintOverlay";
    }

    /// <summary>True while the vein tiles are highlighted.</summary>
    public bool VeinHighlight => _veins;

    /// <summary>Number of vein tiles drawn by the last redraw (explored, with stock, inside the camera window).</summary>
    public int VeinTilesDrawn => _veinTiles;

    /// <summary>Connects the overlay to the world view and the selection it frames.</summary>
    public void Attach(WorldView view, BuildingSelection selection)
    {
        _view = view;
        _selection = selection;
        ZIndex = OverlayZIndex;
    }

    /// <summary>Shows the preview of a <paramref name="width"/>×<paramref name="height"/> footprint with its top-left tile at (x, y).</summary>
    public void ShowPreview(int x, int y, int width, int height, PlacementResult result)
    {
        if (_hasPreview && _x == x && _y == y && _width == width && _height == height && _result == result)
        {
            return;
        }

        _hasPreview = true;
        (_x, _y, _width, _height, _result) = (x, y, width, height, result);
        QueueRedraw();
    }

    /// <summary>Pieces of the line being dragged (one footprint diamond each: green when it is placed, red when Core refuses it, amber when the materials do not reach it); empty when none.</summary>
    public IReadOnlyList<LineTile> Line => _line;

    /// <summary>Planned pieces drawn as see-through building sprites; empty when none.</summary>
    public IReadOnlyList<LineTile> Ghosts => _ghosts;

    /// <summary>Shows a dragged line of <paramref name="width"/> by <paramref name="height"/> footprints, replacing the previous one.</summary>
    public void ShowLine(IReadOnlyList<LineTile> tiles, int width, int height)
    {
        if (_lineWidth == width && _lineHeight == height && _line.SequenceEqual(tiles))
        {
            return;
        }

        _line.Clear();
        _line.AddRange(tiles);
        (_lineWidth, _lineHeight) = (width, height);
        QueueRedraw();
    }

    /// <summary>Hides the dragged line.</summary>
    public void HideLine()
    {
        if (_line.Count > 0)
        {
            _line.Clear();
            QueueRedraw();
        }
    }

    /// <summary>
    /// Shows the pieces of <paramref name="tiles"/> that are placed (<see cref="LineState.Ok"/>) as see-through sprites of
    /// <paramref name="buildingId"/> at its finished look, a wall in the frame for its neighbour mask (<see cref="LineTile.Join"/>,
    /// counting the other planned pieces), so the player sees the fence as it will stand.
    /// </summary>
    public void SetGhosts(IReadOnlyList<LineTile> tiles, string buildingId, int rotation)
    {
        if (_ghostBuilding == buildingId && _ghostRotation == rotation && _ghosts.SequenceEqual(tiles))
        {
            return;
        }

        _ghosts.Clear();
        _ghosts.AddRange(tiles);
        (_ghostBuilding, _ghostRotation) = (buildingId, rotation);
        QueueRedraw();
    }

    /// <summary>Removes the planned sprites.</summary>
    public void ClearGhosts()
    {
        if (_ghosts.Count > 0)
        {
            _ghosts.Clear();
            QueueRedraw();
        }
    }

    /// <summary>Turns the vein highlight on or off (on while a mine is chosen).</summary>
    public void SetVeinHighlight(bool on)
    {
        if (_veins == on)
        {
            return;
        }

        _veins = on;
        _veinWindow = default;
        _veinTick = -1;
        _veinTiles = 0;
        QueueRedraw();
    }

    /// <summary>Hides the preview.</summary>
    public void HidePreview()
    {
        if (_hasPreview)
        {
            _hasPreview = false;
            QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        // The selection frame follows the building (a move changes its place, a demolition removes it).
        (int X, int Y, int W, int H, bool Has) now = CurrentSelection();
        if (now != _drawnSelection)
        {
            _drawnSelection = now;
            QueueRedraw();
        }

        if (_veins && _view?.Simulation is { } sim)
        {
            Rect2I window = _view.Camera.VisibleTileRect;
            if (window != _veinWindow || sim.Tick / VeinRefreshTicks != _veinTick)
            {
                _veinWindow = window;
                _veinTick = sim.Tick / VeinRefreshTicks;
                QueueRedraw();
            }
        }
    }

    public override void _Draw()
    {
        GameWorld? world = _view?.Simulation?.World;
        if (_view is null || world is null || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return;
        }

        if (_veins)
        {
            DrawVeins(art, world);
        }

        if (_hasPreview)
        {
            DrawPreview(art, world);
        }

        foreach (LineTile piece in _line)
        {
            for (int ty = piece.Y; ty < piece.Y + _lineHeight; ty++)
            {
                for (int tx = piece.X; tx < piece.X + _lineWidth; tx++)
                {
                    if (BuildingGeometry.InMap(world, tx, ty))
                    {
                        (Color fill, Color line) = piece.State switch
                        {
                            LineState.Ok => (_okFill, _okLine),
                            LineState.OverBudget => (_overFill, _overLine),
                            _ => (_badTileFill, _badLine),
                        };
                        DrawTile(BuildingGeometry.TileTop(art, world, tx, ty), fill, line);
                    }
                }
            }
        }

        if (_ghosts.Count > 0)
        {
            DrawGhosts(art, world);
        }

        if (_drawnSelection.Has)
        {
            (int x, int y, int w, int h, _) = _drawnSelection;
            Vector2 top = BuildingGeometry.TileTop(art, world, x, y) + new Vector2(0, -IsoProjection.HalfHeight);
            Vector2 right = BuildingGeometry.TileTop(art, world, x + w - 1, y) + new Vector2(IsoProjection.HalfWidth, 0);
            Vector2 bottom = BuildingGeometry.TileTop(art, world, x + w - 1, y + h - 1) + new Vector2(0, IsoProjection.HalfHeight);
            Vector2 left = BuildingGeometry.TileTop(art, world, x, y + h - 1) + new Vector2(-IsoProjection.HalfWidth, 0);
            DrawPolyline([top, right, bottom, left, top], _selectionLine, 2f);
        }
    }

    private (int X, int Y, int W, int H, bool Has) CurrentSelection()
    {
        if (_selection is null || _view?.Simulation is not { World: { } world } sim || !world.Buildings.TryGet(_selection.Selected, out Building building))
        {
            return default;
        }

        (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        return (building.X, building.Y, w, h, true);
    }

    private void DrawVeins(WorldArt art, GameWorld world)
    {
        _veinTiles = 0;
        Rect2I window = _view!.Camera.VisibleTileRect;
        for (int ty = window.Position.Y; ty < window.End.Y; ty++)
        {
            for (int tx = window.Position.X; tx < window.End.X; tx++)
            {
                if (!WorldNames.IsVein(world.Tiles.GetEffectiveResource(tx, ty)) || !world.Fog.IsExplored(tx, ty))
                {
                    continue;
                }

                _veinTiles++;
                Vector2 c = BuildingGeometry.TileTop(art, world, tx, ty);
                Vector2[] diamond =
                [
                    c + new Vector2(0, -IsoProjection.HalfHeight),
                    c + new Vector2(IsoProjection.HalfWidth, 0),
                    c + new Vector2(0, IsoProjection.HalfHeight),
                    c + new Vector2(-IsoProjection.HalfWidth, 0),
                ];
                DrawColoredPolygon(diamond, _veinFill);
                DrawPolyline([diamond[0], diamond[1], diamond[2], diamond[3], diamond[0]], _veinLine, 1f);
            }
        }
    }

    // The planned sprites, back to front (the sprite is drawn like BuildingLayer does: its origin pixel on the footprint's bottom corner).
    private void DrawGhosts(WorldArt art, GameWorld world)
    {
        if (_view?.Simulation is not { } sim || !sim.Content.TryGet(_ghostBuilding, out BuildingDef def))
        {
            return;
        }

        (int width, int height) = Construction.FootprintOf(def, _ghostRotation);
        foreach (LineTile piece in _ghosts.Where(g => g.Ok).OrderBy(g => g.X + g.Y).ThenBy(g => g.X))
        {
            if (!BuildingLayer.TryGetFrame(art.Table, def, 1, BuildingLayer.FinishedStage, piece.Join, out AtlasCell cell) || !BuildingGeometry.InMap(world, piece.X, piece.Y))
            {
                continue;
            }

            _ghostAtlas ??= CellAnimation.LoadAtlas(art.Table, cell.Atlas);
            if (_ghostAtlas is null)
            {
                return;
            }

            Vector2 bottom = BuildingGeometry.BottomPixel(art, world, piece.X, piece.Y, width, height);
            var size = new Vector2(cell.Region.Size.X, cell.Region.Size.Y);
            Vector2 topLeft = bottom - new Vector2(cell.Origin.X, cell.Origin.Y);

            // A quarter turn mirrors the art (a negative width flips it inside the same rectangle).
            Rect2 target = (_ghostRotation & 1) == 1 ? new Rect2(topLeft + new Vector2(size.X, 0), new Vector2(-size.X, size.Y)) : new Rect2(topLeft, size);
            DrawTextureRectRegion(_ghostAtlas, target, new Rect2(cell.Region.Position, cell.Region.Size), _ghostTint);
        }
    }

    private void DrawTile(Vector2 c, Color fill, Color line)
    {
        Vector2[] diamond =
        [
            c + new Vector2(0, -IsoProjection.HalfHeight),
            c + new Vector2(IsoProjection.HalfWidth, 0),
            c + new Vector2(0, IsoProjection.HalfHeight),
            c + new Vector2(-IsoProjection.HalfWidth, 0),
        ];
        DrawColoredPolygon(diamond, fill);
        DrawPolyline([diamond[0], diamond[1], diamond[2], diamond[3], diamond[0]], line, 1f);
    }

    private void DrawPreview(WorldArt art, GameWorld world)
    {
        bool ok = _result.IsOk;
        for (int ty = _y; ty < _y + _height; ty++)
        {
            for (int tx = _x; tx < _x + _width; tx++)
            {
                if (!BuildingGeometry.InMap(world, tx, ty))
                {
                    continue;
                }

                Vector2 c = BuildingGeometry.TileTop(art, world, tx, ty);
                Vector2[] diamond =
                [
                    c + new Vector2(0, -IsoProjection.HalfHeight),
                    c + new Vector2(IsoProjection.HalfWidth, 0),
                    c + new Vector2(0, IsoProjection.HalfHeight),
                    c + new Vector2(-IsoProjection.HalfWidth, 0),
                ];
                bool offending = !ok && tx == _result.TileX && ty == _result.TileY;
                DrawColoredPolygon(diamond, ok ? _okFill : offending ? _badTileFill : _badFill);
                DrawPolyline([diamond[0], diamond[1], diamond[2], diamond[3], diamond[0]], ok ? _okLine : _badLine, 1f);
            }
        }
    }
}
