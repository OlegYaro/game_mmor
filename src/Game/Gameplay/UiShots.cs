using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI review screenshots (<c>-- --autostart --ui-shots=DIR</c>, <c>tools/ui-shots.sh</c>): sets up a small settlement through
/// Core commands (the same path as the console: reveal, give, build, spawnresident), then opens every panel in turn and saves
/// the window as PNG files into DIR: the bare HUD, the build menu per tab, the inspector of a house, a field and a mine, the
/// residents and storage windows, command mode with and without fighters, the alarm and the opened map. Quits when done.
/// Needs a window (headless does not render). Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots : Node
{
    private const int BuildTicks = 160;
    private const int SearchRings = 40;

    private GameRoot _root = null!;
    private SimulationHost _host = null!;
    private string _dir = string.Empty;
    private int _count;

    /// <summary>Starts the run on the next frame.</summary>
    public void Start(GameRoot root, SimulationHost host, string dir)
    {
        _root = root;
        _host = host;
        _dir = dir;
        System.IO.Directory.CreateDirectory(dir);
        Callable.From(Begin).CallDeferred();
    }

    private void Begin()
    {
        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        if (GameSettings.UiShotsScene == "forts")
        {
            await RunFortsAsync();
            GetTree().Quit(0);
            return;
        }

        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            await Shot("00_start");
            Dictionary<string, EntityId> built = Setup();
            await Frames(10);
            await Shot("01_hud");

            var menu = _root.GetNode<BuildMenu>("Ui/BuildMenu");
            menu.ToggleVisible();
            foreach (string category in menu.Categories)
            {
                menu.SelectCategory(category);
                menu.PreviewFirst();
                await Shot("02_build_" + category);
            }

            menu.ToggleVisible();
            foreach (string id in new[] { "house", "field", "mine", "storage", "campfire" })
            {
                if (built.TryGetValue(id, out EntityId entity))
                {
                    _root.Selection.Select(entity);
                    await Shot("03_inspector_" + id);
                }
            }

            _root.Selection.Clear();
            var residents = _root.GetNode<ResidentsWindow>("Ui/ResidentsWindow");
            residents.Open();
            await Shot("04_residents");
            residents.Close();
            var storage = _root.GetNode<StorageWindow>("Ui/StorageWindow");
            storage.Open();
            if (built.TryGetValue("storage", out EntityId store))
            {
                storage.Select(store);
            }

            await Shot("05_storage");
            storage.Close();

            if (_root.CommandMode is { } mode)
            {
                mode.SetMode(InputMode.Command);
                await Shot("06_command_empty");
                mode.SetMode(InputMode.Hero);
                for (int i = 0; i < 4; i++)
                {
                    _host.Send(new SpawnResidentCommand("guard"));
                }

                _host.Simulation.Step(3);
                mode.SetMode(InputMode.Command);
                mode._Process(0);
                mode.SetSelection(mode.Squad.Select(m => m.Entity), add: false);
                await Shot("07_command_fighters");
                mode.SetMode(InputMode.Hero);
            }

            _host.Send(new SetAlarmCommand(true));
            _host.Console.Execute("raid orc 40");
            _host.Simulation.Step(30);
            await Shot("08_alarm_raid");
            _host.Send(new SetAlarmCommand(false));
            _host.Simulation.Step();

            if (_root.Minimap is { } map)
            {
                map.ToggleExpanded();
                await Shot("09_map_expanded");
                map.ToggleExpanded();
            }

            if (_root.Minimap is { Window: null } zoomed)
            {
                zoomed.ToggleExpanded();
                await Frames(2);
                if (zoomed.Window is { } window)
                {
                    window.ZoomAt(window.MapRect.Size / 2, 4);
                }

                await Shot("09_map_zoomed");
                zoomed.ToggleExpanded();
            }

            var pause = _root.GetNode<Game.Menu.PauseMenu>("Ui/PauseMenu");
            pause.Open();
            await Shot("10_pause");
            pause.Close();
            await Shot("11_end");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }

        GetTree().Quit(0);
    }

    // A settlement: center, storage, houses, a field, a wheat field, a sawmill and a mine (when a vein is near), residents.
    private Dictionary<string, EntityId> Setup()
    {
        CoreSimulation sim = _host.Simulation;
        var built = new Dictionary<string, EntityId>();
        _host.Send(new RevealAllCommand());
        sim.Step();
        Give("wood", 10);
        Place(built, "campfire");
        sim.Step(BuildTicks);
        foreach (string id in new[] { "storage", "house", "field", "sawmill", "mine", "wheat_field" })
        {
            Give("wood", 60);
            Give("stone", 30);
            Place(built, id);
        }

        sim.Step(BuildTicks);
        Give("wood", 60);
        Give("stone", 40);
        if (built.TryGetValue("storage", out EntityId storage))
        {
            _host.Send(new DepositHeroItemsCommand(storage));
            sim.Step();
        }

        Give("wood", 12);
        for (int i = 0; i < 5; i++)
        {
            _host.Send(new SpawnResidentCommand(string.Empty));
        }

        sim.Step(40);
        if (sim.World?.Map.Start is { } start)
        {
            _root.CenterOn(start.X, start.Y);
        }

        return built;
    }

    private void Give(string item, int count)
    {
        _host.Send(new GiveItemCommand(item, count));
        _host.Simulation.Step();
    }

    private void Place(Dictionary<string, EntityId> built, string id)
    {
        CoreSimulation sim = _host.Simulation;
        if (sim.World is not { } world)
        {
            return;
        }

        var start = world.Map.Start;
        if (id == "mine")
        {
            // A mine stands on a vein: try around the veins nearest to the start.
            foreach (Core.WorldGen.Vein vein in world.Map.Veins.OrderBy(v => Math.Abs(v.X - start.X) + Math.Abs(v.Y - start.Y)).Take(6))
            {
                for (int dy = -2; dy <= 1; dy++)
                {
                    for (int dx = -2; dx <= 1; dx++)
                    {
                        if (Construction.CheckPlacement(sim, id, vein.X + dx, vein.Y + dy, 0).IsOk && TryPlace(built, id, vein.X + dx, vein.Y + dy))
                        {
                            return;
                        }
                    }
                }
            }
        }

        for (int ring = 2; ring < SearchRings; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring || !Construction.CheckPlacement(sim, id, x, y, 0).IsOk)
                    {
                        continue;
                    }

                    TryPlace(built, id, x, y);
                    return;
                }
            }
        }

        GD.Print($"UI_SHOTS: no place for {id}");
    }

    private bool TryPlace(Dictionary<string, EntityId> built, string id, int x, int y)
    {
        GameWorld world = _host.Simulation.World!;
        long before = world.LastBuildingEventSequence;
        _host.Send(new PlaceBuildingCommand(id, x, y));
        _host.Simulation.Step();
        if (world.LastBuildingEventSequence == before + 1 && world.BuildingEvents[^1] is { Result: BuildResult.Ok } placed)
        {
            built[id] = placed.Building;
            return true;
        }

        return false;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }

    private async Task Shot(string name)
    {
        await Frames(6);
        Image image = GetViewport().GetTexture().GetImage();
        string path = System.IO.Path.Combine(_dir, name + ".png");
        Error result = image.SavePng(path);
        _count++;
        GD.Print($"UI_SHOTS {path} {image.GetWidth()}x{image.GetHeight()} ({result})");
    }
}
