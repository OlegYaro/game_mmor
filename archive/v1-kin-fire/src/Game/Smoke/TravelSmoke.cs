using Core.Entities;
using Core.Sim;
using Core.Travel;
using Core.WorldGen;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The world map mode and the travel (M5 slice C5, FR-WORLD-16, FR-UI-11; step 4 wave 4.9, A3-17, UX-28: no screen «В пути») part of the
/// smoke test: M opens the world map mode, a click target shows the time before the player confirms and a too near one the refusal, "В путь"
/// sends the travel and the map stays open with the hero's banner on its route, the time takes ×8 by itself, the banner moves, the town keeps
/// its world drawn and its input, a message of the town pauses the time, the arrival is a toast and the time goes back to ×1, and
/// "Отменить" of the panel stops a second trip. Zooming out past the widest step opens the map. Returns null when everything passed,
/// otherwise the reason.
/// </summary>
public static class TravelSmoke
{
    private const int MapSize = 64;
    private const ulong Seed = 214;
    private const string Folder = "user://smoke_travel";
    private const int BuildTicks = 130;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "travel: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(Seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "travel: new game did not start " + startError;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        BuildingUiSmoke.Give(host, "wood", 5);
        if (BuildingUiSmoke.Place(host, "campfire") == EntityId.None)
        {
            return "travel: no place for the campfire";
        }

        sim.Step(BuildTicks);
        host.Send(new RevealAllCommand());
        host.Send(new SpawnResidentCommand());
        sim.Step(2);
        if (root.Minimap is not { } minimap || root.TravelToasts is not { } toastsNode || root.GetNodeOrNull<Hud>("Ui/Root/Hud") is not { } hud)
        {
            return "travel: the minimap, the travel toasts or the HUD are missing";
        }

        // M: the world map mode.
        minimap._UnhandledKeyInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.M });
        if (minimap.Window is not { } window || root.InputState.Mode != InputMode.WorldMap)
        {
            return $"travel: M did not open the world map mode (mode {root.InputState.Mode})";
        }

        root._Process(0);
        if (!root.InputState.WorldInputBlocked)
        {
            return "travel: the world map mode does not block the world input";
        }

        GameWorld world = sim.World!;
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        window.PickTarget(heroAt.TileX + 1, heroAt.TileY);
        TravelPanel panel = window.Travel;
        if (panel.Plan.Refusal != TravelRefusal.TooNear || !panel.GoButton.Disabled || panel.StatusText.Length == 0)
        {
            return $"travel: a target next to the hero is not refused as too near ({panel.Plan.Refusal})";
        }

        if (FindTarget(sim) is not { } target)
        {
            return "travel: no explored target the hero can travel to";
        }

        window.PickTarget(target.X, target.Y);
        if (!panel.Plan.CanStart || panel.GoButton.Disabled || panel.StatusText.Length == 0 || panel.Listed.Count == 0)
        {
            return $"travel: the panel shows no time or no companions ({panel.Plan.Refusal}, {panel.Listed.Count} listed)";
        }

        var toasts = new List<string>();
        host.Toast += toasts.Add;
        toastsNode.Sync();
        host.Scheduler.IsPaused = false;
        host.Scheduler.TrySetSpeed(GameSpeed.X1);
        panel.GoButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!minimap.IsExpanded || root.InputState.Mode != InputMode.WorldMap)
        {
            return $"travel: \"В путь\" closed the map (mode {root.InputState.Mode}): the map must stay open with the banner";
        }

        sim.Step();
        hud._Process(0);
        toastsNode.Sync();
        TravelRecord? travel = world.Factions.Travel;
        if (travel is null || !host.IsTravelling || !panel.OnTheWay)
        {
            return "travel: the party did not set out";
        }

        if (host.Scheduler.Speed != GameSpeed.X8 || host.Scheduler.IsPaused)
        {
            return $"travel: the time did not take the travel's speed ({host.Scheduler.Speed}, paused {host.Scheduler.IsPaused})";
        }

        if (root.View is not { Visible: true } view || view.ProcessMode == Node.ProcessModeEnum.Disabled)
        {
            return "travel: the world is hidden or stopped while the party travels (the screen «В пути» is gone)";
        }

        // The banner of the hero: on its route at the start, moving towards the target as the time goes.
        if (minimap.Armies.FirstOrDefault(a => a.Kind == MapArmyKind.Hero) is not { } first || first.ToTile != travel.TargetTile)
        {
            return "travel: the map has no banner of the hero's travel";
        }

        long ticks = travel.ArriveTick - travel.StartTick;
        sim.Step((int)(ticks / 2));
        MapArmy? half = minimap.Armies.FirstOrDefault(a => a.Kind == MapArmyKind.Hero);
        if (half is null || half.Tile == first.Tile || half.ProgressPermille is < 300 or > 700)
        {
            return $"travel: the banner did not move along the route (tile {first.Tile} → {half?.Tile}, {half?.ProgressPermille} ‰)";
        }

        if (minimap.Marks.Any(m => m.Kind == MinimapMarkKind.Hero))
        {
            return "travel: the hero is still marked at the place he left from";
        }

        panel.Refresh();
        if (!panel.CancelButton.Visible || panel.GoButton.Visible)
        {
            return "travel: the panel does not show «Отменить» for the trip on its way";
        }

        // A message of the town pauses the time on a travel.
        hud.Warp.News = () => 1;
        hud._Process(0);
        if (!host.Scheduler.IsPaused || host.Scheduler.Speed != GameSpeed.X1 || hud.Warp.LastStop != "ui.warp.stop.news")
        {
            return $"travel: a message did not pause the travelling time ({host.Scheduler.Speed}, paused {host.Scheduler.IsPaused}, '{hud.Warp.LastStop}')";
        }

        hud.Warp.News = null;
        host.Scheduler.IsPaused = false;
        sim.Step((int)ticks);
        hud._Process(0);
        toastsNode.Sync();
        if (host.IsTravelling || sim.World!.Factions.Travel is not null)
        {
            return "travel: the trip did not end";
        }

        Position arrived = sim.Positions.Get(world.HeroEntity);
        if (Math.Max(Math.Abs(arrived.TileX - target.X), Math.Abs(arrived.TileY - target.Y)) > sim.Content.Travel.PlaceRadiusTiles
            || !toasts.Contains(toastsNode.Tr("event.travel.arrived")))
        {
            return "travel: the hero is not at the target or there is no arrival toast";
        }

        if (host.Scheduler.Speed != GameSpeed.X1)
        {
            return $"travel: the time did not go back to ×1 at the arrival ({host.Scheduler.Speed})";
        }

        // A second trip back home is cancelled from the panel.
        panel.Refresh();
        host.Send(new TravelCommand(heroAt.TileX, heroAt.TileY, default));
        sim.Step();
        panel.Refresh();
        if (!panel.OnTheWay || !panel.CancelButton.Visible)
        {
            return "travel: the way back did not start";
        }

        panel.CancelButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        toastsNode.Sync();
        panel.Refresh();
        if (host.IsTravelling || panel.OnTheWay || !toasts.Contains(toastsNode.Tr("event.travel.cancelled")))
        {
            return "travel: \"Отменить\" did not stop the party";
        }

        // The camera's farthest step is the map: out past the widest step opens it, in past the closest zoom closes it.
        minimap.Window?.Close();
        if (minimap.IsExpanded || root.View?.Camera is not { } camera)
        {
            return "travel: the map did not close";
        }

        camera.SetZoom(WorldCamera.Steps[0]);
        camera.StepZoom(-1);
        if (!minimap.IsExpanded || minimap.Window is not { } byZoom || !byZoom.IsFading && WorldCamera.Settings.MapFadeSeconds > 0f)
        {
            return "travel: zooming out past the widest step did not open the map with a fade";
        }

        // The window is laid out on the next frame; the wheel's way back is the same call the window makes once it is.
        if (byZoom.MapRect.Size.X > 0)
        {
            byZoom.ZoomAt(byZoom.MapRect.Size / 2, 40);
            byZoom.ZoomAt(byZoom.MapRect.Size / 2, 1);
        }
        else
        {
            minimap.CloseToCity(Vector2.Zero);
        }

        if (minimap.IsExpanded || root.InputState.Mode == InputMode.WorldMap)
        {
            return "travel: zooming in past the map's closest zoom did not bring the city back";
        }

        return BattleOnTheMarch(host, root, minimap, hud);
    }

    // Review of 12.12.2026 (ADR 0043): the battle mode has no guard of a travel since the screen «В пути» went. A raid on the town while the hero
    // marches with the map open: its warning stops the trip at once (×8 drops), and its deployment opens the battle mode over the closed map, the
    // hero on the map.
    private static string? BattleOnTheMarch(SimulationHost host, GameRoot root, MinimapView minimap, Hud hud)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (FindTarget(sim) is not { } target)
        {
            return "travel: no target for the march before the raid";
        }

        minimap._UnhandledKeyInput(new InputEventKey { Pressed = true, PhysicalKeycode = Key.M });
        host.Scheduler.IsPaused = false;
        host.Send(new TravelCommand(target.X, target.Y, default));
        sim.Step();
        hud._Process(0);
        if (!host.IsTravelling || !minimap.IsExpanded || host.Scheduler.Speed != GameSpeed.X8)
        {
            return $"travel: the march before the raid did not set out with the map open at ×8 ({host.IsTravelling}, map {minimap.IsExpanded}, {host.Scheduler.Speed})";
        }

        host.Send(new DevTestRaidCommand(12, "auto", Ram: false));
        sim.Step();
        hud._Process(0);
        root.UpdateBattleMode(0.016);
        if (host.IsTravelling || Core.Battle.BattleRules.CityTheatre(world) is not { Scale: Core.Battle.BattleScale.Full } theatre)
        {
            return $"travel: a raid on the town did not stop the march ({host.IsTravelling}) or opened no full defence";
        }

        if (world.Heroes.Get(world.HeroEntity).Activity == Core.Heroes.HeroActivity.Travelling || host.Scheduler.Speed == GameSpeed.X8)
        {
            return $"travel: after the raid's warning the hero is still away or the time runs at {host.Scheduler.Speed}";
        }

        for (int i = 0; i < 20_000 && theatre.Phase == Core.Battle.BattlePhase.Threat; i++)
        {
            sim.Step();
        }

        root.UpdateBattleMode(0.016);
        if (!root.InputState.BattleActive || !ReferenceEquals(root.BattleTheatre, theatre) || minimap.IsExpanded || host.IsTravelling)
        {
            return $"travel: the raid after the march did not open the battle mode at {theatre.Phase} (mode {root.InputState.Mode}, map {minimap.IsExpanded})";
        }

        root.LeaveBattle();
        GD.Print($"Smoke travel: a raid stopped the march, its {theatre.Phase} opened the battle mode over the map");
        return null;
    }

    // An explored tile 18 to 26 tiles from the hero that a travel alone can go to now.
    private static (int X, int Y)? FindTarget(CoreSimulation sim)
    {
        Position heroAt = sim.Positions.Get(sim.World!.HeroEntity);
        for (int r = 18; r <= 26; r++)
        {
            for (int y = heroAt.TileY - r; y <= heroAt.TileY + r; y++)
            {
                for (int x = heroAt.TileX - r; x <= heroAt.TileX + r; x++)
                {
                    if (Math.Max(Math.Abs(x - heroAt.TileX), Math.Abs(y - heroAt.TileY)) == r && TravelRules.Plan(sim, x, y, []).CanStart)
                    {
                        return (x, y);
                    }
                }
            }
        }

        return null;
    }
}
