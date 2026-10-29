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
/// The world map mode and the travel (M5 slice C5, FR-WORLD-16, FR-UI-11) part of the smoke test: M opens the world map mode, a
/// click target shows the time before the player confirms and a too near one the refusal, "В путь" sends the travel and closes
/// the map, the screen "В пути" covers the world and blocks its input, the host runs the trip in batches within the frame budget
/// until the party arrives (toast), and "Отменить" stops a second trip. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class TravelSmoke
{
    private const int MapSize = 64;
    private const ulong Seed = 214;
    private const string Folder = "user://smoke_travel";
    private const int BuildTicks = 130;
    private const int MaxFrames = 200;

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
        if (root.Minimap is not { } minimap || root.TravelScreen is not { } screen)
        {
            return "travel: the minimap or the travel screen is missing";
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
        screen.Sync();
        panel.GoButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (minimap.IsExpanded || root.InputState.Mode != InputMode.Hero)
        {
            return $"travel: \"В путь\" did not close the map and give the hero back (mode {root.InputState.Mode})";
        }

        sim.Step();
        screen.Sync();
        root._Process(0);
        TravelRecord? travel = world.Factions.Travel;
        if (travel is null || !screen.IsShown || !host.IsTravelling || !root.InputState.WorldInputBlocked || screen.EtaText.Length == 0)
        {
            return "travel: the party did not set out, or the travel screen does not cover the world";
        }

        // The host runs whole ticks in batches within the frame budget until the party arrives.
        int frames = 0;
        while (host.IsTravelling && frames < MaxFrames)
        {
            host.RunTravelFrame(SimulationHost.TravelFrameBudgetMicroseconds);
            frames++;
        }

        screen.Sync();
        long ticks = travel.ArriveTick - travel.StartTick;
        if (host.IsTravelling || sim.Tick != travel.ArriveTick || frames >= ticks || screen.IsShown)
        {
            return $"travel: the trip of {ticks} ticks did not end in batches ({frames} frames, tick {sim.Tick}, arrive {travel.ArriveTick})";
        }

        Position arrived = sim.Positions.Get(world.HeroEntity);
        if (Math.Max(Math.Abs(arrived.TileX - target.X), Math.Abs(arrived.TileY - target.Y)) > sim.Content.Travel.PlaceRadiusTiles
            || !toasts.Contains(screen.Tr("event.travel.arrived")))
        {
            return "travel: the hero is not at the target or there is no arrival toast";
        }

        // A second trip back home is cancelled from the travel screen.
        host.Send(new TravelCommand(heroAt.TileX, heroAt.TileY, default));
        sim.Step();
        screen.Sync();
        if (!screen.IsShown)
        {
            return "travel: the way back did not start";
        }

        screen.CancelButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        screen.Sync();
        if (host.IsTravelling || screen.IsShown || !toasts.Contains(screen.Tr("event.travel.cancelled")))
        {
            return "travel: \"Отменить\" did not stop the party";
        }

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
