using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The rotation review scene (<c>-- --ui-shots-scene=rotation</c>, <c>UI_SHOTS_SCENE=rotation tools/ui-shots.sh</c>; ADR 0010,
/// «Поворот зданий: картинка»): every rotatable building put straight into the world twice, unturned and turned a quarter,
/// finished and under construction (stages 1 and 2), then the build mode preview of the non-square ones in both orientations
/// over free ground (the see-through picture over the footprint; a barracks without its requirement shows it red, a gate off a
/// wall line shows none, as every refused line piece), the inspector of the turned storage and the details of the build menu
/// before and after Rotate. The pieces are a dev shortcut past the era and the builders: nothing is saved, the run quits after the shots.
/// </summary>
public partial class UiShots
{
    // The rotatable buildings, one row each: unturned, a quarter turn, the turned one at stages 1 and 2 (5 tiles apart).
    private static readonly string[] _rotatable = ["storage", "barracks", "sawmill", "gate", "house", "forge"];

    // The non-square ones previewed in build mode.
    private static readonly string[] _previewed = ["storage", "barracks", "sawmill", "gate"];

    private async Task RunRotationAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            var built = new Dictionary<string, EntityId>();
            Give("wood", 10);
            Place(built, "campfire");
            sim.Step(BuildTicks);

            // One row per building, 5 tiles apart: finished l1 r0, r1; then the turned building under construction at stages 1 and 2.
            var taken = new List<Rect2I>();
            var rows = new List<(string Id, Rect2I Area, Dictionary<Piece, EntityId> Ids)>();
            foreach (string id in _rotatable)
            {
                Piece[] row = [new(id, 0, 0), new(id, 5, 0, 1), new(id, 10, 0, 1), new(id, 15, 0, 1)];
                if (!TryPutGroup(sim, row, taken, out Rect2I area, out Dictionary<Piece, EntityId> ids))
                {
                    GD.PushError($"UI_SHOTS: no flat place for the {id} row");
                    continue;
                }

                rows.Add((id, area, ids));
                foreach ((Piece piece, EntityId entity) in ids)
                {
                    if (piece.X >= 10)
                    {
                        // Under construction: about a third (stage 1) or two thirds (stage 2) done.
                        ref Building b = ref sim.World!.Buildings.Get(entity);
                        Building constructing = b with { State = BuildingState.Constructing };
                        int total = Construction.TotalTicks(sim.Content, constructing);
                        b = constructing with { TicksLeft = total - (total * (piece.X == 10 ? 350 : 650) / 1000) };
                    }
                }
            }

            sim.Step();
            WorldView? view = FindView(_root);
            if (view is null)
            {
                GD.PushError("UI_SHOTS: no world view");
                return;
            }

            view.Camera.FollowProvider = null;
            view.Camera.FollowTarget = null;
            view.Camera.KeyPanEnabled = true;
            view.Camera.Release();
            if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Root/Toasts") is { } toasts)
            {
                toasts.Visible = false;
            }

            BuildingLayer? layer = _root.GetNodeOrNull<BuildingLayer>("BuildingLayer");
            _root.GetNode<CanvasLayer>("Ui").Visible = false;
            foreach ((string id, Rect2I area, Dictionary<Piece, EntityId> ids) in rows)
            {
                foreach ((Piece piece, EntityId entity) in ids)
                {
                    GD.Print($"UI_SHOTS piece {piece.Id} r{piece.Rotation} at +{piece.X},+{piece.Y}: {layer?.FrameIdOf(entity)} flip {layer?.SpriteOf(entity)?.FlipH}");
                }

                await FortShot(view, $"rot_{id}_built", area.Position + new Vector2I(4, 1), 3, 6f);
                await FortShot(view, $"rot_{id}_constructing", area.Position + new Vector2I(14, 1), 3, 6f);
            }

            _root.GetNode<CanvasLayer>("Ui").Visible = true;
            if (rows.FirstOrDefault(r => r.Id == "storage") is { Ids: { } storageRow } && storageRow.FirstOrDefault(p => p.Key.Rotation == 1).Value is { } turned && turned != EntityId.None)
            {
                // The inspector's picture of a turned building is mirrored like its sprite.
                _root.Selection.Select(turned);
                await Shot("rot_inspector_storage_r1");
                _root.Selection.Clear();
            }

            await PreviewShots(view, sim);
            await MenuShots();
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    // Build mode over free ground beside the group: the pointer on a tile, the preview with its picture, then a quarter turn.
    private async Task PreviewShots(WorldView view, CoreSimulation sim)
    {
        if (!WorldArt.TryGetShared(out WorldArt art, out _) || sim.World is not { } world)
        {
            return;
        }

        Give("wood", 200);
        Give("stone", 200);
        BuildMode mode = _root.BuildMode;
        foreach (string id in _previewed)
        {
            // One spot for all: free for a storage in both orientations (a barracks or a gate may still be red for its requirements).
            if (!sim.Content.TryGet("storage", out BuildingDef spot) || !FindPreviewSpot(sim, spot, out int x, out int y))
            {
                GD.PushError($"UI_SHOTS: no free spot to preview {id}");
                continue;
            }

            mode.Begin(id);
            for (int turn = 0; turn < 2; turn++)
            {
                view.Camera.SetZoom(4f);
                view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, x + 1, y + 1));
                await Frames(2);
                Hover(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, x, y)));
                await Frames(4);
                GD.Print($"UI_SHOTS preview {id} r{mode.Rotation} at {x},{y}: {mode.Placement}");
                await Shot($"rot_preview_{id}_r{mode.Rotation}");
                mode.RotateStep();
            }

            mode.Cancel();
        }
    }

    // A free spot for the building in both orientations near the start (inside the territory).
    private static bool FindPreviewSpot(CoreSimulation sim, BuildingDef def, out int x, out int y)
    {
        var start = sim.World!.Map.Start;
        Position hero = sim.Positions.Get(sim.World.HeroEntity);
        for (int ring = 3; ring < SearchRings; ring++)
        {
            for (y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) == ring && Math.Abs(x - hero.TileX) + Math.Abs(y - hero.TileY) > 8
                        && IsFreeGround(Construction.CheckPlacement(sim, def.Id, x, y, 0, EntityId.None))
                        && IsFreeGround(Construction.CheckPlacement(sim, def.Id, x, y, 1, EntityId.None)))
                    {
                        return true;
                    }
                }
            }
        }

        x = y = 0;
        return false;
    }

    // The ground is free when the only refusals are about the town, not the tiles: the rows above already reached the era's limit of
    // storages (wave 3, MOT-003), and a barracks or a gate may lack its requirements; the preview then shows red, which is fine here.
    private static bool IsFreeGround(PlacementResult result) =>
        result.IsOk || result.Reason is BuildResult.EraLimit or BuildResult.NotEnoughMaterials or BuildResult.RequirementNotMet;

    // The build menu's details of a non-square building before and after Rotate.
    private async Task MenuShots()
    {
        var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        menu.ToggleVisible();
        foreach (string id in new[] { "storage", "house" })
        {
            if (_host.Content.TryGet(id, out BuildingDef def))
            {
                menu.SelectCategory(def.Category);
            }

            menu.Preview(id);
            menu.PendingRotation = 0;
            menu.Refresh();
            await Shot($"rot_menu_{id}_r0");
            menu.PendingRotation = 1;
            menu.Refresh();
            await Shot($"rot_menu_{id}_r1");
        }

        menu.ToggleVisible();
    }
}
