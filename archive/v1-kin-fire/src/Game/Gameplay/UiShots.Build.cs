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
/// and on a free one. Step 2 wave 2.7 (P-256): the shelf is the one build menu, the build ring is gone. Step 3a, wave 3а.5: the wall ring's
/// ghost and its waiting sites in a village, the field over the good land (<c>b30</c>…<c>b32</c>). Not a test: the pictures are looked at by a
/// person.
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
        await RoadShots(view, art, world);
    }

    // Step 3a (A1-18, A1-19): the road tool's ghost along a line (green tiles, the plate with the class, the price and «R другая дорога»), the
    // road laid, the square's ghost as a rectangle and the square laid with a well in its middle and a market at its side.
    private async Task RoadShots(WorldView view, WorldArt art, Core.Sim.GameWorld world)
    {
        CoreSimulation sim = _host.Simulation;
        BuildMode mode = _root.BuildMode;
        if (Construction.CenterTile(sim) is not { } center || !FindRoadPreviewSpot(sim, center, out int x, out int y))
        {
            GD.Print("UI_SHOTS roads: no free block near the center");
            return;
        }

        Give("stone", 60);
        mode.BeginRoad(area: false);
        view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, x + 4, y + 3));
        await Frames(2);
        mode.BeginRoadDrag(x, y);
        GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, x + 8, y)));
        await Frames(6);
        GD.Print($"UI_SHOTS road ghost {mode.RoadKind} from {x},{y}: {mode.RoadPreview?.Laid} tiles «{mode.Plate?.LineText}»");
        await Shot("b24_road_ghost");
        mode.FinishRoad(x + 8, y);
        _host.Simulation.Step();
        mode.Cancel();
        await Frames(6);
        await Shot("b25_road_laid");

        mode.BeginRoad(area: true);
        mode.BeginRoadDrag(x + 2, y + 2);
        GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, x + 6, y + 6)));
        await Frames(6);
        GD.Print($"UI_SHOTS square ghost {mode.RoadKind}: {mode.RoadPreview?.Laid} tiles, {mode.RoadPreview?.Reason} «{mode.Plate?.LineText}»");
        await Shot("b26_square_ghost");
        mode.FinishRoad(x + 6, y + 6);
        _host.Simulation.Step();
        mode.Cancel();
        Smoke.BuildingRenderSmoke.PutFinished(sim, "well", x + 4, y + 4, 0, []);
        Smoke.BuildingRenderSmoke.PutFinished(sim, "market", x + 7, y + 3, 0, []);
        await Frames(10);
        await Shot("b27_square_well_market");
        await ProsperityShots(sim);
    }

    // Step 3a, wave 3а.3 (A1-09): the top bar's «Достаток» with its card (the parts, what the town hall asks for, what lifts it), and the
    // advisor with its prosperity line (a camp asks for nothing yet: the requests are in the winter scene's w3_10).
    private async Task ProsperityShots(CoreSimulation sim)
    {
        sim.Step(sim.Calendar.TicksPerDay / 4);
        Hud hud = _root.Hud;
        hud.Resources.RefreshNow();
        await Frames(4);
        bool card = hud.OpenCard(ResourceBar.ProsperitySlot);
        await Frames(6);
        GD.Print($"UI_SHOTS prosperity {hud.Resources.ValueText(ResourceBar.ProsperitySlot)}{hud.Resources.ExtraText(ResourceBar.ProsperitySlot)} card {card}, requests {sim.World!.OpenRequests.Count}");
        await Shot("b28_prosperity_card");
        hud.HideCard();
        if (hud.Advisor is { } advisor)
        {
            advisor.Refresh(1.0);
            await Frames(6);
            GD.Print($"UI_SHOTS advisor «{advisor.ProblemText}» / «{advisor.RequestsText}» / «{advisor.ProsperityText}»");
            await Shot("b29_advisor_prosperity"); // a camp: no requests yet (they come with the village: w3_10_advisor_requests)
        }

        await RingShots(sim);
    }

    // Step 3a, wave 3а.5 (A1-27, A1-25): a village (four residents and the town hall); the ring tool's ghost around it — walls as see-through
    // sprites, the towers' and the gate's tiles, the plate with the pieces, the price and the queue —, the ring's sites waiting in the queue, and
    // the field tool over the good land (the green hatching and the plate «Хорошая земля: урожай +N %»).
    private async Task RingShots(CoreSimulation sim)
    {
        if (FindView(_root) is not { } view || !WorldArt.TryGetShared(out WorldArt art, out _) || sim.World is not { } world)
        {
            return;
        }

        for (int i = world.Residents.Count; i < 4; i++)
        {
            _host.Send(new Core.Sim.SpawnResidentCommand(string.Empty));
        }

        sim.Step(2);
        Give("wood", 200);
        Give("stone", 60);
        if (Construction.CenterTile(sim) is not { } camp || !FindHallSpot(sim, camp, out int hx, out int hy))
        {
            GD.Print("UI_SHOTS ring: no place for the town hall");
            return;
        }

        _host.Send(new Core.Sim.PlaceBuildingCommand("town_hall", hx, hy));
        sim.Step(sim.Calendar.TicksPerDay / 4);

        // The village comes with a resident who arrives at the finished town hall with four living there (the era then stays).
        for (int i = 0; i < 2; i++)
        {
            _host.Send(new Core.Sim.SpawnResidentCommand(string.Empty));
            sim.Step();
        }

        if (Construction.CenterTile(sim) is not { } center)
        {
            return;
        }

        RingPlan? ring = null;
        string tried = string.Empty;
        for (int r = 7; r <= 12 && ring is null; r++)
        {
            RingPlan plan = Rings.Plan(sim, center.X - r, center.Y - r, center.X + r, center.Y + r);
            ring = plan.Reason == BuildResult.Ok && plan.Refused <= 6 ? plan : null;
            tried += $" r{r}:{plan.Reason}/{plan.Refused}";
        }

        GD.Print($"UI_SHOTS ring: era {Construction.CurrentEra(sim).Id}, tried{tried}");

        BuildMode mode = _root.BuildMode;
        view.Camera.SetZoom(1.4f);
        if (ring is { } shown)
        {
            mode.BeginRing();
            view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, center.X, center.Y));
            await Frames(2);
            mode.BeginRingDrag(shown.Left, shown.Top);
            GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, shown.Right, shown.Bottom)));
            await Frames(8);
            GD.Print($"UI_SHOTS ring ghost {shown.Left},{shown.Top}–{shown.Right},{shown.Bottom}: «{mode.Plate?.LineText}»");
            await Shot("b30_ring_ghost");
            mode.FinishRing(shown.Right, shown.Bottom);
            sim.Step();
            mode.Cancel();
            await Frames(10);
            GD.Print($"UI_SHOTS ring sites: {world.BlueprintQueue.Count(b => b.Ring > 0)} waiting");
            await Shot("b31_ring_sites");
        }
        else
        {
            GD.Print("UI_SHOTS ring: no square around the center takes a ring");
        }

        // The field over the good land.
        if (sim.Content.TryGet("field", out BuildingDef field) && FindGoodFieldSpot(sim, field, center, out int fx, out int fy))
        {
            mode.Begin("field");
            view.Camera.CenterOnWorld(BuildingGeometry.TileTop(art, world, fx, fy));
            await Frames(2);
            GetViewport().WarpMouse(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, fx, fy)));
            await Frames(8);
            GD.Print($"UI_SHOTS good land: {_root.Overlay?.GoodLandTilesDrawn} tiles lit, field at {fx},{fy} «{mode.Plate?.LineText}»");
            await Shot("b32_good_land");
            mode.Cancel();
        }
        else
        {
            GD.Print("UI_SHOTS good land: no field spot on good land near the center");
        }
    }

    // The town hall's spot nearest to the camp that the strict check takes now.
    private static bool FindHallSpot(CoreSimulation sim, (int X, int Y) center, out int x, out int y)
    {
        for (int r = 1; r < 32; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Construction.CheckPlacement(sim, "town_hall", center.X + dx, center.Y + dy, 0).IsOk)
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

    // A field spot on good land nearest to the center that an order takes.
    private static bool FindGoodFieldSpot(CoreSimulation sim, BuildingDef field, (int X, int Y) center, out int x, out int y)
    {
        for (int r = 2; r < 64; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    (int sx, int sy) = (center.X + dx, center.Y + dy);
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && Core.Economy.GoodLand.BonusPercent(sim.Content, sim.World!, field, sx, sy, 0) > 0
                        && Construction.CheckOrder(sim, "field", sx, sy, 0).IsOk)
                    {
                        (x, y) = (sx, sy);
                        return true;
                    }
                }
            }
        }

        (x, y) = (0, 0);
        return false;
    }

    // The top-left tile of a free 10×8 block of plain ground nearest to the center (a trail takes every tile, nothing to clear).
    private static bool FindRoadPreviewSpot(CoreSimulation sim, (int X, int Y) center, out int x, out int y)
    {
        for (int r = 4; r < 48; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int sx = center.X + dx;
                    int sy = center.Y + dy;
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r
                        && BuiltRoads.Plan(sim, sx, sy, sx + 9, sy + 7, true, Core.Tiles.RoadClass.Trail, false) is { Laid: 80, Clearing: 0 })
                    {
                        (x, y) = (sx, sy);
                        return true;
                    }
                }
            }
        }

        (x, y) = (0, 0);
        return false;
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
