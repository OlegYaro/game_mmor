using Core.Buildings;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The raid part of the smoke test (M4, slice C3): on a 512² map (every one has an orc camp) a campfire, a guard and a
/// farmer; the console forces an orc raid. At the warning the HUD's raid panel shows the alarm and the arrow of the
/// warning's direction, a toast comes, the minimap marks the entry; the farmer shelters and is not drawn; at the arrival the
/// minimap marks the raiders; the bell ends the alarm. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class RaidSmoke
{
    private const int MapSize = 512;
    private const string Folder = "user://smoke_raid";
    private const int BuildTicks = 130;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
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
                return "raid: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "raid: new game did not start " + startError;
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
        if (root.RaidPanel is not RaidPanel panel)
        {
            return "raid: the raid panel is missing";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!world.Factions.Settlements.Any(s => s.Faction == 2))
        {
            return "raid: the 512² map has no orc camp";
        }

        var toasts = new List<string>();
        host.Toast += toasts.Add;
        host.Send(new RevealAllCommand());
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        var start = world.Map.Start;
        bool placed = false;
        for (int ring = 2; ring < 32 && !placed; ring++)
        {
            for (int x = start.X - ring; x <= start.X + ring && !placed; x++)
            {
                if (Construction.CheckPlacement(sim, "campfire", x, start.Y + ring, 0).IsOk)
                {
                    host.Send(new PlaceBuildingCommand("campfire", x, start.Y + ring));
                    placed = true;
                }
            }
        }

        sim.Step(BuildTicks);
        host.Send(new SpawnResidentCommand("guard"));
        host.Send(new SpawnResidentCommand("farmer"));
        sim.Step(3);
        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        panel.Refresh(0);
        if (world.Factions.Parties.Count != 1)
        {
            return "raid: the forced raid was not decided";
        }

        PartyRecord party = world.Factions.Parties[0];
        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        if (!panel.AlarmShown || !panel.IncomingText.StartsWith(RaidPanel.ArrowOf(direction), StringComparison.Ordinal))
        {
            return $"raid: the panel shows alarm {panel.AlarmShown}, incoming '{panel.IncomingText}' (direction {direction})";
        }

        if (!toasts.Any(t => t.StartsWith(RaidPanel.ArrowOf(direction), StringComparison.Ordinal)))
        {
            return $"raid: no warning toast with the arrow ({string.Join(" | ", toasts)})";
        }

        if (MinimapView.RaidMarks(sim, null) != 1)
        {
            return "raid: the minimap does not mark the entry";
        }

        while (sim.Tick < party.ArriveTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        int raiders = RaidTactics.MembersOf(world, party.Id).Count;
        if (raiders == 0 || MinimapView.RaidMarks(sim, null) != raiders || panel.IncomingText.Length != 0)
        {
            return $"raid: {raiders} raiders arrived, minimap marks {MinimapView.RaidMarks(sim, null)}, incoming '{panel.IncomingText}'";
        }

        if (!world.Residents.Values.ToArray().Any(r => r.State == ResidentState.Sheltered))
        {
            return "raid: the farmer is not sheltered";
        }

        panel.RingBell();
        sim.Step();
        panel.Refresh(0.1);
        if (world.Combat.Alarm.On || panel.AlarmShown)
        {
            return "raid: the bell did not end the alarm";
        }

        GD.Print($"Smoke raid: warning from the {direction} with the arrow, alarm, minimap marks, {raiders} raiders, bell OK");
        return null;
    }
}
