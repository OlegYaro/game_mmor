using System.Globalization;
using Core.Sim;
using Core.WorldGen;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The atmosphere review scene (<c>-- --ui-shots-scene=atmo</c>, <c>UI_SHOTS_SCENE=atmo tools/ui-shots.sh</c>; ADR 0016): a town
/// of finished buildings (houses of every level, the workshops, fields, a wall with a gate and a tower) put straight into the
/// world (the dev shortcut of the forts scene), about a hundred residents spawned through Core commands, then shots of the town at
/// zoom 1 and 2, a river and a forest, and a frame-time sample while the camera circles over the town with the game running
/// (vsync off). Every look the atmosphere has (effects quality, colour preset, state tint) gets its own shots and sample.
/// </summary>
public partial class UiShots
{
    // About a hundred residents: the town the owner measures FPS with (docs/audit/_atm_1_visual.md, §14).
    private const int TownResidents = 100;
    private const double SampleSeconds = 6.0;
    private const float CircleRadius = 220f;

    // Size of the town group (its pieces span 18 x 15 tiles).
    private static readonly Vector2I _townSize = new(18, 15);

    // The town (offsets from its corner): rows of houses and workshops with one-tile lanes, fields, a wall line with a gate and a tower.
    private static readonly Piece[] _town =
    [
        .. Line("wall", 0, 0, 6, 0, 1), new("gate", 6, 0), .. Line("wall", 8, 0, 6, 0, 1), new("tower", 14, -1, Level: 2),
        new("house", 0, 2), new("house", 3, 2, Level: 2), new("house", 6, 2, Level: 3), new("house", 9, 2, Level: 2), new("house", 12, 2, Level: 3), new("house", 15, 2),
        new("storage", 0, 5, Level: 2), new("forge", 4, 5, Level: 2), new("smelter", 7, 5, Level: 2), new("bakery", 10, 5, Level: 3), new("mill", 13, 5, Level: 2), new("stonecutter", 16, 5),
        new("sawmill", 0, 8, Level: 2), new("house", 4, 8, Level: 3), new("field", 7, 8), new("wheat_field", 11, 8), new("house", 15, 8, Level: 2),
        new("house", 0, 12), new("house", 3, 12, Level: 2), new("barracks", 6, 12), new("well", 10, 12), new("market", 12, 12), new("house", 15, 12, Level: 3),
        new("campfire", 10, 9),
    ];

    private async Task RunAtmosphereAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            // The campfire is a piece of the town: the residents spawn at it and live among the houses.
            if (!TryPutGroup(sim, _town, [], out Rect2I area, out _))
            {
                GD.PushError("UI_SHOTS: no flat place for the town");
                return;
            }

            for (int i = 0; i < TownResidents; i++)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
            }

            sim.Step(300);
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
            _root.GetNode<CanvasLayer>("Ui").Visible = false;
            if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Root/Toasts") is { } toasts)
            {
                toasts.Visible = false;
            }

            Vector2I centre = area.Position + (area.Size / 2);
            GameWorld world = sim.World!;
            Vector2I? river = Nearest(world, centre, (x, y) => world.Map.Terrain.IsRiver(x, y), 600);
            Vector2I? forest = Nearest(world, centre, (x, y) => world.Map.Terrain.GetBiome(x, y) == Biome.Forest
                && world.Tiles.GetEffectiveResource(x, y) == ResourceKind.Tree, 200);
            GD.Print($"UI_SHOTS town at {area}, {world.Residents.Count} residents, river {river}, forest {forest}");

            Atmosphere atmo = view.Atmosphere;
            GD.Print($"UI_SHOTS hour {sim.Now.Hour}:{sim.Now.Minute:D2}, atmosphere data {(atmo.Data is null ? "missing" : "loaded")}, state {atmo.State}");
            foreach (Game.Sim.EffectsQuality quality in Enum.GetValues<Game.Sim.EffectsQuality>())
            {
                atmo.SetQuality(quality);
                await AtmosphereLook(view, "atmo_" + quality.ToString().ToLowerInvariant(), centre, river, forest);
            }

            // The colour presets and the state tints at high quality (the states forced for the picture).
            atmo.SetQuality(Game.Sim.EffectsQuality.High);
            foreach (GradePreset preset in atmo.Data?.Presets ?? [])
            {
                atmo.PresetId = preset.Id;
                await FortShot(view, $"atmo_preset_{preset.Id}", centre, 2);
            }

            atmo.PresetId = atmo.Data?.DefaultPreset ?? string.Empty;
            foreach (AtmosphereState state in Enum.GetValues<AtmosphereState>())
            {
                atmo.ForcedState = state;
                atmo.Settle();
                await FortShot(view, $"atmo_state_{state.ToString().ToLowerInvariant()}", centre, 2);
            }

            // The real alarm: the state comes from the simulation, not forced.
            atmo.ForcedState = null;
            _host.Send(new SetAlarmCommand(true));
            sim.Step();
            atmo.Settle();
            GD.Print($"UI_SHOTS alarm on: atmosphere state {atmo.State}");
            _host.Send(new SetAlarmCommand(false));
            sim.Step();
            atmo.Settle();
            GD.Print($"UI_SHOTS alarm off: atmosphere state {atmo.State}");

            // The morning mist: the game runs on to the peak of the mist in the data (hour 0 is dawn).
            long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
            float peak = atmo.Data?.Mist.PeakHour ?? 1.5f;
            long now = (sim.Now.Hour * ticksPerHour) + (sim.Now.Minute * ticksPerHour / 60);
            long target = (long)(peak * ticksPerHour);
            sim.Step((int)(((target - now) % sim.Calendar.TicksPerDay + sim.Calendar.TicksPerDay) % sim.Calendar.TicksPerDay));
            GD.Print($"UI_SHOTS mist at {sim.Now.Hour}:{sim.Now.Minute:D2}");
            await FortShot(view, "atmo_mist_z1", centre, 1);
            if (river is { } wet)
            {
                await FortShot(view, "atmo_mist_river_z2", wet, 2);
            }

            // Birds over the town, sparks over the fires, leaves from the trees, dust under the walkers: the game runs a moment while
            // the bell sends the residents running (the look stays the peaceful one, forced) and the hero walks into the town.
            await FortShot(view, "atmo_life_start_z2", centre, 2);
            atmo.ForcedState = AtmosphereState.Normal;
            _host.Send(new SetAlarmCommand(true));
            _host.Send(new MoveHeroCommand(centre.X, centre.Y));
            view.Ambient.LaunchFlock();
            _host.Scheduler.IsPaused = false;
            await Frames(90);
            _host.Scheduler.IsPaused = true;
            await Shot("atmo_life_z2");
            _host.Send(new SetAlarmCommand(false));
            sim.Step();
            atmo.ForcedState = null;
            (int sparks, int dust, int leaves, int birds) = view.Ambient.Census();
            GD.Print($"UI_SHOTS particles sparks {sparks} dust {dust} leaves {leaves} birds {birds} fires {view.Ambient.FireCount} capacity {view.Ambient.Capacity}");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError($"UI_SHOTS failed: {e}");
        }
    }

    // Close-ups (zoom 4) of the town's corner: the wall, the tower and the first houses; the workshops with their hearths.
    private static readonly Vector2I[] _closeUps = [new(12, 2), new(6, 6)];

    // Shots of the town (zoom 1, 2 and close), the river and the forest, then the frame-time sample.
    private async Task AtmosphereLook(WorldView view, string prefix, Vector2I town, Vector2I? river, Vector2I? forest)
    {
        _host.Scheduler.IsPaused = true;
        await FortShot(view, $"{prefix}_town_z1", town, 1);
        await FortShot(view, $"{prefix}_town_z2", town, 2);
        Vector2I corner = town - (_townSize / 2);
        for (int i = 0; i < _closeUps.Length; i++)
        {
            await FortShot(view, $"{prefix}_close{i}_z4", corner + _closeUps[i], 3);
        }

        if (river is { } r)
        {
            await FortShot(view, $"{prefix}_river_z2", r, 2);
        }

        if (forest is { } f)
        {
            await FortShot(view, $"{prefix}_forest_z2", f, 2);
        }

        await SampleFps(view, prefix, town);
    }

    // Circles the camera over the town at zoom 1 with the game running and vsync off; prints the average and 1 % low FPS.
    private async Task SampleFps(WorldView view, string label, Vector2I town)
    {
        DisplayServer.VSyncMode vsync = DisplayServer.WindowGetVsyncMode();
        int maxFps = Engine.MaxFps;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        _host.Scheduler.IsPaused = false;
        view.Camera.SetZoom(1f);
        Vector2 centre = WorldArt.TryGetShared(out WorldArt art, out _) && _host.Simulation.World is { } world
            ? BuildingGeometry.TileTop(art, world, town.X, town.Y)
            : Vector2.Zero;
        await Frames(10);
        var frames = new List<double>();
        ulong start = Time.GetTicksUsec();
        ulong last = start;
        while ((Time.GetTicksUsec() - start) / 1e6 < SampleSeconds)
        {
            double t = (Time.GetTicksUsec() - start) / 1e6;
            view.Camera.CenterOnWorld(centre + (new Vector2(Mathf.Cos((float)t), Mathf.Sin((float)t) * 0.5f) * CircleRadius));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            ulong now = Time.GetTicksUsec();
            frames.Add((now - last) / 1000.0);
            last = now;
        }

        _host.Scheduler.IsPaused = true;
        DisplayServer.WindowSetVsyncMode(vsync);
        Engine.MaxFps = maxFps;
        frames.Sort();
        double avg = 1000.0 * frames.Count / frames.Sum();
        int tail = Math.Max(1, frames.Count / 100);
        double p1 = 1000.0 / frames.Skip(frames.Count - tail).Average();
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"UI_SHOTS fps {label} avg={avg:0.0} p1_low={p1:0.0} frames={frames.Count} residents={_host.Simulation.World?.Residents.Count}"));
    }

    // The tile nearest to `from` (square rings, walked along their border) that passes `test`, or null within `rings` tiles.
    private static Vector2I? Nearest(GameWorld world, Vector2I from, Func<int, int, bool> test, int rings)
    {
        for (int ring = 0; ring < rings; ring++)
        {
            int side = Math.Max(1, 2 * ring);
            for (int i = 0; i < side * 4; i++)
            {
                int k = i % side;
                (int x, int y) = (i / side) switch
                {
                    0 => (from.X - ring + k, from.Y - ring),
                    1 => (from.X + ring, from.Y - ring + k),
                    2 => (from.X + ring - k, from.Y + ring),
                    _ => (from.X - ring, from.Y + ring - k),
                };
                if (world.Map.Terrain.Contains(x, y) && test(x, y))
                {
                    return new Vector2I(x, y);
                }
            }
        }

        return null;
    }
}
