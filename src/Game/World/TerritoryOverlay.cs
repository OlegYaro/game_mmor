using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Geometry;
using Core.Sim;
using Game.Gameplay;
using Godot;

namespace Game.World;

/// <summary>
/// The territories of the outposts (P-58), drawn above the fog while they matter: when an outpost is chosen in the build
/// mode (or being moved) and when an outpost is selected. Each outpost's disc is shaded and ringed; in the build mode the disc
/// the new outpost would have follows the preview (green when Core accepts the place, red otherwise), and the ring of the
/// farthest place from the center (<see cref="BuildingDef.MaxCenterDistance"/>) and the center's own territory are outlined.
/// Everything comes from Core (<see cref="Outposts"/>, <see cref="Construction"/>); it is only redrawn when what it shows
/// changes. Add it as a child of the <see cref="WorldView"/> with <see cref="Attach"/>.
/// </summary>
public partial class TerritoryOverlay : Node2D
{
    /// <summary>Draw order: just below the footprint overlay, above the fog.</summary>
    public const int OverlayZIndex = FootprintOverlay.OverlayZIndex - 1;

    private const int RingSegments = 96;

    private static readonly Color _zoneFill = new(0.35f, 0.65f, 1f, 0.12f);
    private static readonly Color _zoneLine = new(0.55f, 0.8f, 1f, 0.9f);
    private static readonly Color _okFill = new(0.3f, 0.9f, 0.4f, 0.14f);
    private static readonly Color _okLine = new(0.6f, 1f, 0.65f, 0.95f);
    private static readonly Color _badFill = new(0.95f, 0.25f, 0.2f, 0.12f);
    private static readonly Color _badLine = new(1f, 0.55f, 0.5f, 0.95f);
    private static readonly Color _reachLine = new(1f, 0.9f, 0.4f, 0.6f);
    private static readonly Color _centerLine = new(1f, 1f, 1f, 0.45f);

    private WorldView? _view;
    private BuildMode? _mode;
    private BuildingSelection? _selection;
    private FootprintOverlay? _footprint;
    private string _shown = string.Empty;
    private readonly List<(Territory Disc, Color Fill, Color Line)> _discs = [];
    private readonly List<(Territory Ring, Color Line)> _rings = [];

    /// <summary>True while anything is drawn.</summary>
    public bool IsShowing => _discs.Count > 0 || _rings.Count > 0;

    /// <summary>Discs drawn by the last update (outposts, and the preview's in the build mode).</summary>
    public IReadOnlyList<Territory> Discs => _discs.Select(d => d.Disc).ToArray();

    /// <summary>Connects the overlay to the world view, the build mode, the building selection and the footprint preview; returns itself.</summary>
    public TerritoryOverlay Attach(WorldView view, BuildMode mode, BuildingSelection selection, FootprintOverlay footprint)
    {
        _view = view;
        _mode = mode;
        _selection = selection;
        _footprint = footprint;
        Name = "TerritoryOverlay";
        ZIndex = OverlayZIndex;
        return this;
    }

    public override void _Process(double delta)
    {
        Collect();
        string shown = string.Join(";", _discs.Select(d => $"{d.Disc}{d.Line}")) + "|" + string.Join(";", _rings.Select(r => r.Ring.ToString()));
        if (shown != _shown)
        {
            _shown = shown;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        GameWorld? world = _view?.Simulation?.World;
        if (world is null || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return;
        }

        foreach ((Territory disc, Color fill, Color line) in _discs)
        {
            FillDisc(art, world, disc, fill);
            DrawRing(art, world, disc, line, 2f);
        }

        foreach ((Territory ring, Color line) in _rings)
        {
            DrawRing(art, world, ring, line, 1.5f);
        }
    }

    // What to show now: nothing unless an outpost is chosen in the build mode or selected.
    private void Collect()
    {
        _discs.Clear();
        _rings.Clear();
        if (_view?.Simulation is not { World: { } world } sim)
        {
            return;
        }

        bool building = _mode?.BuildingId is { } id && sim.Content.TryGet(id, out BuildingDef chosen) && Outposts.IsOutpost(chosen);
        bool selected = _selection is { } selection && world.Buildings.TryGet(selection.Selected, out Building b)
            && Outposts.IsOutpost(Construction.DefOf(sim.Content, b));
        if (!building && !selected)
        {
            return;
        }

        foreach (OutpostZone zone in Outposts.Zones(sim))
        {
            bool mine = _selection?.Selected == zone.Entity || _mode?.MovingBuilding == zone.Entity;
            _discs.Add((zone.Now, _zoneFill, mine ? _okLine : _zoneLine));
        }

        if (!building || _mode?.BuildingId is not { } buildingId || !sim.Content.TryGet(buildingId, out BuildingDef def))
        {
            return;
        }

        if (Construction.GetTerritory(sim) is { } territory)
        {
            _rings.Add((territory, _centerLine));
            if (def.MaxCenterDistance is { } reach)
            {
                _rings.Add((new Territory(territory.CenterX, territory.CenterY, reach), _reachLine));
            }
        }

        if (_footprint is { HasPreview: true } footprint)
        {
            (int x, int y, int width, int height) = footprint.PreviewRect;
            var disc = new Territory(x + ((width - 1) / 2), y + ((height - 1) / 2), def.Levels[0].TerritoryRadius);
            bool ok = footprint.PreviewIsOk;
            _discs.Add((disc, ok ? _okFill : _badFill, ok ? _okLine : _badLine));
        }
    }

    // One translucent diamond per tile of the disc that is on the map.
    private void FillDisc(WorldArt art, GameWorld world, Territory disc, Color fill)
    {
        for (int y = disc.CenterY - disc.Radius; y <= disc.CenterY + disc.Radius; y++)
        {
            for (int x = disc.CenterX - disc.Radius; x <= disc.CenterX + disc.Radius; x++)
            {
                if (!BuildingGeometry.InMap(world, x, y) || !disc.Contains(x, y))
                {
                    continue;
                }

                Vector2 c = BuildingGeometry.TileTop(art, world, x, y);
                DrawColoredPolygon(
                [
                    c + new Vector2(0, -IsoProjection.HalfHeight),
                    c + new Vector2(IsoProjection.HalfWidth, 0),
                    c + new Vector2(0, IsoProjection.HalfHeight),
                    c + new Vector2(-IsoProjection.HalfWidth, 0),
                ], fill);
            }
        }
    }

    // The circle through the disc's rim, following the ground height of the tile under each point.
    private void DrawRing(WorldArt art, GameWorld world, Territory disc, Color line, float width)
    {
        var points = new Vector2[RingSegments + 1];
        float radius = disc.Radius + 0.5f;
        for (int i = 0; i <= RingSegments; i++)
        {
            float angle = Mathf.Tau * i / RingSegments;
            float fx = disc.CenterX + (radius * Mathf.Cos(angle));
            float fy = disc.CenterY + (radius * Mathf.Sin(angle));
            int tx = Math.Clamp((int)MathF.Round(fx), 0, world.Size - 1);
            int ty = Math.Clamp((int)MathF.Round(fy), 0, world.Size - 1);
            float ox = fx - tx;
            float oy = fy - ty;
            points[i] = BuildingGeometry.TileTop(art, world, tx, ty)
                + new Vector2((ox - oy) * IsoProjection.HalfWidth, (ox + oy) * IsoProjection.HalfHeight);
        }

        DrawPolyline(points, line, width);
    }
}
