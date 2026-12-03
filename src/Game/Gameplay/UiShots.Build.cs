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
/// and on a free one, and the build ring of the settings (the categories, the arc of «Еда» with the mill pointed at). The setting is put
/// back afterwards. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunBuildAsync()
    {
        BuildMenuMode before = UserSettings.BuildMenu;
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            Give("wood", 120);
            Give("stone", 40);
            await Frames(10);
            UserSettings.SetBuildMenu(BuildMenuMode.Shelf);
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

            // The build ring of the settings: the categories, then the arc of «Еда» with the mill pointed at.
            UserSettings.SetBuildMenu(BuildMenuMode.Ring);
            if (_root.BuildRing is { } ring)
            {
                Vector2 middle = GetViewport().GetVisibleRect().Size / 2;
                _root.ToggleBuildMenu(middle);
                await Frames(4);
                await Shot("b20_ring_categories");
                ring.ShowCategory(menu.Categories.ToList().IndexOf("food"));
                int mill = ring.ArcIds.ToList().IndexOf("mill");
                ring.PointBuilding(Math.Max(0, mill));
                await Seconds(1.2);
                await Shot("b21_ring_food_mill");
                ring.Close();
            }

            GD.Print($"UI_SHOTS done: {_count} files in {_dir} (shelf {menu.Size})");
        }
        catch (Exception e)
        {
            GD.PrintErr($"UI_SHOTS: failed: {e}");
            GetTree().Quit(1);
        }
        finally
        {
            UserSettings.SetBuildMenu(before);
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
    }
}
