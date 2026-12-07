using Core.Buildings;
using Core.Content;
using Core.Entities;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 6 screenshots of the build menu (<c>UI_SHOTS_SCENE=build</c>; mockup 03_build): a small settlement stands, then the shelf on
/// «Еда» with the mill pointed at (its hover card over the tile, its price lit in the top bar), a category with its locked buildings folded
/// into the group and unfolded, every category in turn, the ghost of a building on a taken spot (the plate at the cursor with the refusal)
/// and on a free one. Step 2 wave 2.7 (P-256): the shelf is the one build menu, the build ring is gone. Not a test: the pictures are looked
/// at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunBuildAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            Give("wood", 120);
            Give("stone", 40);
            await Frames(10);
            var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
            menu.ToggleVisible();
            await ShelfShot(menu, "food", "mill", "b01_shelf_food_mill");

            // A category with buildings that are not open yet: folded into the group, then unfolded.
            string? locked = menu.Categories.FirstOrDefault(c => menu.IdsOf(c).Any(menu.IsLocked));
            if (locked is not null)
            {
                menu.SelectCategory(locked);
                menu.Preview(null);
                await Frames(4);
                await Shot($"b02_shelf_{locked}_folded");
                menu.SetLaterOpen(true);
                menu.Preview(menu.IdsOf(locked).First(menu.IsLocked));
                await Frames(4);
                await Shot($"b03_shelf_{locked}_unfolded");
            }

            int index = 4;
            foreach (string tab in menu.Categories)
            {
                await ShelfShot(menu, tab, menu.IdsOf(tab).FirstOrDefault(), $"b{index++:00}_shelf_{tab}");
            }

            menu.Hover(null);
            menu.ToggleVisible();
            await GhostShots(built);
            GD.Print($"UI_SHOTS done: {_count} files in {_dir} (shelf {menu.Size})");
        }
        catch (Exception e)
        {
            GD.PrintErr($"UI_SHOTS: failed: {e}");
            GetTree().Quit(1);
        }
    }

    // The shelf on `tab` with `id` pointed at: its hover card over the tile and its price in the top bar; the site rises for a second.
    private async Task ShelfShot(BuildMenu menu, string tab, string? id, string name)
    {
        menu.SelectCategory(tab);
        menu.Preview(id);
        menu.Hover(id);
        _root.Hud.Resources.RefreshNow();
        await Seconds(1.2);
        await Shot(name);
        menu.Hover(null);
    }

    // The ghost of a house on the storage (taken: the plate says why) and on a free spot (the plate says what a click does).
    private async Task GhostShots(Dictionary<string, EntityId> built)
    {
        CoreSimulation sim = _host.Simulation;
        if (FindView(_root) is not { } view || !WorldArt.TryGetShared(out WorldArt art, out _) || sim.World is not { } world)
        {
            return;
        }

        BuildMode mode = _root.BuildMode;
        view.Camera.SetZoom(2f);
        if (built.TryGetValue("storage", out EntityId storage) && world.Buildings.TryGet(storage, out Building taken))
        {
            mode.Begin("house");
            view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, taken.X, taken.Y));
            await Frames(2);
            Vector2 at = view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, taken.X, taken.Y));
            GetViewport().WarpMouse(at);
            await Frames(6);
            GD.Print($"UI_SHOTS ghost on the storage at {taken.X},{taken.Y} ({at}, mouse {GetViewport().GetMousePosition()}, over {GetViewport().GuiGetHoveredControl()?.Name}): "
                + $"{mode.Placement} «{mode.Plate?.LineText}» shown {mode.Plate?.Visible}");
            await Shot("b18_ghost_refused");
            mode.Cancel();
        }

        if (sim.Content.TryGet("house", out BuildingDef house) && FindPreviewSpot(sim, house, out int x, out int y))
        {
            mode.Begin("house");
            view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, x, y));
            await Frames(2);
            GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, x, y)));
            await Frames(6);
            await Shot("b19_ghost_free");
            mode.Cancel();
        }

        await ForestShots(view, art, world);
    }

    // Step 3a (A1-16, A1-03): the ghost of a house on the forest (amber trees, the plate with the clock: «Расчистка: N»), its site waiting
    // in the queue (the shelf's «Чертежи» line and the card's ribbon), a house without wood (an amber blueprint), the clearing tool's frame.
    private async Task ForestShots(WorldView view, WorldArt art, Core.Sim.GameWorld world)
    {
        CoreSimulation sim = _host.Simulation;
        BuildMode mode = _root.BuildMode;
        if (Construction.CenterTile(sim) is not { } center || !FindForestPreviewSpot(sim, center, out int fx, out int fy))
        {
            GD.Print("UI_SHOTS forest: no house spot on the forest");
            return;
        }

        mode.Begin("house");
        view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, fx, fy));
        await Frames(2);
        GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, fx, fy)));
        await Frames(6);
        GD.Print($"UI_SHOTS forest ghost at {fx},{fy}: {mode.Placement} «{mode.Plate?.LineText}»");
        await Shot("b20_ghost_forest");
        mode.Cancel();

        // The site placed: it waits for the clearing; the shelf names the queue, the card says what the site waits for.
        _host.Send(new Core.Sim.PlaceBuildingCommand("house", fx, fy));
        _host.Simulation.Step();
        EntityId site = world.Tiles.GetOccupant(fx, fy);
        var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        menu.ToggleVisible();
        await Frames(10);
        GD.Print($"UI_SHOTS queue: «{menu.QueueText}» / «{menu.QueueList}»");
        await Shot("b21_shelf_queue");
        menu.ToggleVisible();
        if (site != EntityId.None)
        {
            _root.Selection.Select(site);
            await Frames(10);
            await Shot("b22_card_site_waiting");
            _root.Selection.Clear();
        }

        // The clearing tool's frame dragged over the forest next to the site.
        (int ax, int ay) = (fx - 4, fy - 4);
        mode.BeginClear();
        mode.BeginClearDrag(ax, ay);
        GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, ax + 8, ay + 8)));
        await Frames(6);
        GD.Print($"UI_SHOTS clear area: {mode.ClearArea} marks {mode.ClearMarkable} «{mode.Plate?.LineText}»");
        await Shot("b23_clear_area");
        mode.Cancel();
    }

    // The house spot nearest to the center where an order waits only for the clearing (the wood given before).
    private static bool FindForestPreviewSpot(CoreSimulation sim, (int X, int Y) center, out int x, out int y)
    {
        for (int r = 2; r < 48; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r
                        && Construction.CheckOrder(sim, "house", center.X + dx, center.Y + dy, 0) is { IsOk: true, Waits: false, Clearing: > 0 })
                    {
                        (x, y) = (center.X + dx, center.Y + dy);
                        return true;
                    }
                }
            }
        }

        (x, y) = (0, 0);
        return false;
    }
}
