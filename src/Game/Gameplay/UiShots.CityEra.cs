using Core.Entities;
using Core.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3a wave 3а.4 screenshots (<c>UI_SHOTS_SCENE=cityera</c>; VIS-10, VIS-11, A1-20): a block of houses of the three levels, a sawmill and a
/// storage in the village look, the same block in the town look with the recolouring wave caught half way, in the fortress look, and the yards
/// of the houses poor, middling and rich up close. The looks and the prosperity of the yards are forced (<see cref="BuildingLayer.LookOverride"/>,
/// <see cref="YardLayer.ProsperityOverride"/>): the era and the prosperity of a real town come with play. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunCityEraAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.GetNodeOrNull<BuildingLayer>("BuildingLayer") is not { } buildings || _root.GetNodeOrNull<YardLayer>("YardLayer") is not { } yards)
            {
                GD.PushError("UI_SHOTS cityera: no view, building layer or yard layer");
                return;
            }

            Piece[] pieces =
            [
                new("house", 0, 0, 0, 1), new("house", 6, 0, 0, 2), new("house", 12, 0, 0, 3),
                new("house", 0, 7, 0, 1), new("house", 6, 7, 0, 2), new("house", 12, 7, 0, 3),
                new("sawmill", 18, 0), new("storage", 18, 7),
            ];
            if (!TryPutGroup(sim, pieces, [], out Rect2I area, out Dictionary<Piece, EntityId> ids))
            {
                GD.PushError("UI_SHOTS cityera: no flat room for the block");
                return;
            }

            (int cx, int cy) = (area.Position.X + (area.Size.X / 2), area.Position.Y + (area.Size.Y / 2));
            view.Camera.SetZoom(2.5f);
            view.Camera.CenterOnTile(cx, cy);

            await SetCityAsync(sim, buildings, yards, BuildingLook.Village, 100, 1.5);
            await Shot("e01_village");
            LogLooks(buildings, ids, pieces);

            // The new era: the wave goes out from the middle of the town; half way some houses are new, the rest still old.
            buildings.LookOverride = BuildingLook.Town;
            yards.ProsperityOverride = 450;
            sim.Step(YardLayer.PlanTicks);
            await Seconds(BuildingLooks.WaveSeconds * 0.5);
            GD.Print($"UI_SHOTS cityera wave: {buildings.WavePending} buildings still wait");
            await Shot("e02_wave_half");
            await Seconds(BuildingLooks.WaveSeconds + 0.5);
            await Shot("e03_town");
            LogLooks(buildings, ids, pieces);

            await SetCityAsync(sim, buildings, yards, BuildingLook.Fortress, 900, BuildingLooks.WaveSeconds + 1.0);
            await Shot("e04_fortress");
            LogLooks(buildings, ids, pieces);

            // The yards up close, one house of level II in each look and with each prosperity.
            Piece close = pieces[1];
            if (ids.TryGetValue(close, out EntityId house) && sim.World!.Buildings.TryGet(house, out Core.Buildings.Building b))
            {
                view.Camera.SetZoom(5f);
                view.Camera.CenterOnTile(b.X + 1, b.Y + 1);
                foreach ((string name, BuildingLook look, int prosperity) in new[] { ("e05_yard_poor", BuildingLook.Village, 100), ("e06_yard_modest", BuildingLook.Town, 450), ("e07_yard_rich", BuildingLook.Fortress, 900) })
                {
                    await SetCityAsync(sim, buildings, yards, look, prosperity, BuildingLooks.WaveSeconds + 0.5);
                    await Shot(name);
                }
            }

            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PrintErr($"UI_SHOTS: failed: {e}");
            GetTree().Quit(1);
        }
    }

    // Forces a look and a prosperity and lets the wave and the yards settle.
    private async Task SetCityAsync(CoreSimulation sim, BuildingLayer buildings, YardLayer yards, BuildingLook look, int prosperity, double seconds)
    {
        buildings.LookOverride = look;
        yards.ProsperityOverride = prosperity;
        sim.Step(YardLayer.PlanTicks);
        await Seconds(seconds);
        await Frames(6);
    }

    private static void LogLooks(BuildingLayer buildings, Dictionary<Piece, EntityId> ids, Piece[] pieces)
    {
        string frames = string.Join(", ", pieces.Where(ids.ContainsKey).Select(p => buildings.FrameIdOf(ids[p]) ?? "none"));
        GD.Print($"UI_SHOTS cityera look {buildings.Look}: {frames}");
    }
}
