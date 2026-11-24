using Core.Entities;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Game.Goals;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5-D screenshots (<c>UI_SHOTS_SCENE=goals</c>, iteration 2, В14 and В11): the goals panel as two compact lines and with its details
/// (the chain of the middle line), the inspector with the art head, the state line and the progress bar, the world map with its icon
/// filters and the parchment plates under the names, the card of a place (a chest, a place of power) and the filters with a layer off. Not
/// a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunGoalsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Selection is not { } selection || _root.Hud.Goals is not { } goals)
            {
                GD.PushError("UI_SHOTS goals: no view, selection or goals panel");
                return;
            }

            goals.Refresh(1.0);
            await Frames(8);
            await Shot("w5d_01_goals_compact");
            goals.ToggleDetails();
            goals.Refresh(1.0);
            await Frames(8);
            await Shot("w5d_02_goals_details");
            goals.ToggleDetails();
            goals.Refresh(1.0);

            _host.Send(new GiveItemCommand("gold", 1000));
            _host.Send(new GiveItemCommand("wood", 200));
            sim.Step(2);
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int x, out int y))
            {
                GD.PushError("UI_SHOTS goals: no room for a building");
                return;
            }

            EntityId hall = Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", x, y, 0, []);
            sim.Step(2);
            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(x + 1, y + 1);
            selection.Select(hall);
            await Frames(8);
            await Shot("w5d_03_inspector_town_hall");
            selection.Select(EntityId.None);

            await GoalsMap(sim);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS goals: " + e);
        }
    }

    // The big map: the filters and the plates, a chest's card, a place of power's card, the filters with chests off.
    private async Task GoalsMap(CoreSimulation sim)
    {
        if (_root.Minimap is not { } minimap)
        {
            GD.PushError("UI_SHOTS goals: no minimap");
            return;
        }

        minimap.ToggleExpanded();
        await Frames(8);
        if (minimap.Window is not { } window)
        {
            return;
        }

        window.ZoomCentered(3);
        await Frames(8);
        await Shot("w5d_04_map_filters_plates");
        GameWorld world = sim.World!;
        foreach (PoiKind kind in new[] { PoiKind.Chest, PoiKind.Lair })
        {
            int index = -1;
            for (int i = 0; i < world.Map.PointsOfInterest.Count && index < 0; i++)
            {
                index = world.Map.PointsOfInterest[i].Kind == kind && MinimapView.ShowsPoiMarker(world, i) ? i : -1;
            }

            if (index < 0)
            {
                GD.PushError($"UI_SHOTS goals: no {kind} on the map");
                continue;
            }

            PointOfInterest poi = world.Map.PointsOfInterest[index];
            (int px, int py) = IsoProjection.TileCenter(poi.X, poi.Y);
            window.PickTarget(poi.X, poi.Y);
            window.ClickAt(window.CurrentLayout().ToLocal(new Vector2(px, py)));
            await Frames(8);
            GD.Print($"UI_SHOTS goals: place {window.Place.StatusText.Replace('\n', ' ')}");
            await Shot(kind == PoiKind.Chest ? "w5d_05_map_place_chest" : "w5d_06_map_place_lair");
        }

        window.LayerBox(MapLayer.Chests).ButtonPressed = false;
        window.LayerBox(MapLayer.Ruins).ButtonPressed = false;
        await Frames(8);
        await Shot("w5d_07_map_filters_off");
        window.LayerBox(MapLayer.Chests).ButtonPressed = true;
        window.LayerBox(MapLayer.Ruins).ButtonPressed = true;
        minimap.ToggleExpanded();
    }
}
